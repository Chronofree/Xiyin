using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Xiyin.Core.Net;

namespace Xiyin.Core.Resource;

// 下载单个文件：先写到“文件名.xydl”，核对通过后改名；大文件按块断点续传
public sealed class FileDownloader
{
    public const int MaxAttempts = 3;
    public const int DefaultParallelism = 4;
    public const string PartSuffix = ".xydl";

    private const int BufferSize = 256 * 1024;

    // 第 1、2 次失败后分别等这么久再试，避免连续请求
    public static readonly TimeSpan[] RetryDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5)];

    private readonly HttpClient _http;
    private readonly TimeSpan _stallTimeout;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly DownloadThrottle? _throttle;

    public FileDownloader(
        HttpClient http,
        TimeSpan? stallTimeout = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        DownloadThrottle? throttle = null)
    {
        _http = http;
        _stallTimeout = stallTimeout ?? TimeSpan.FromSeconds(15);
        _delay = delay ?? ((span, token) => Task.Delay(span, token));
        _throttle = throttle;
    }

    // 下载专用：不自动解压，不限总时长（由“15 秒没有数据”判断卡住）
    public static HttpClient CreateHttpClient() => new(new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.None,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectCallback = FastConnector.Shared.ConnectAsync,
    })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    public Task DownloadAllAsync(
        IReadOnlyList<ResourceFile> files,
        string baseUrl,
        CdnPool cdns,
        string targetRoot,
        TransferProgress progress,
        CancellationToken cancellationToken,
        int parallelism = DefaultParallelism,
        DownloadResume? resume = null)
    {
        var shared = resume ?? new DownloadResume();
        return Parallel.ForEachAsync(
            files,
            new ParallelOptions { MaxDegreeOfParallelism = parallelism, CancellationToken = cancellationToken },
            async (file, token) => await DownloadAsync(
                file, baseUrl, cdns, ResourcePaths.Resolve(targetRoot, file.Dest), progress, token, shared));
    }

    // 未完成的分块文件的总大小，续传前要核对这么多
    public static long PartialBytes(IEnumerable<ResourceFile> files, string targetRoot) =>
        files
            .Where(f => f.Chunks.Count > 0)
            .Where(f =>
            {
                var target = ResourcePaths.Resolve(targetRoot, f.Dest);
                return !IsComplete(f, target) && File.Exists(target + PartSuffix);
            })
            .Sum(f => f.Size);

    // 续传前核对已下载的部分：完整的文件按大小算，未完成的分块文件逐块核对；返回已有的字节数，核对进度记在 progress
    public async Task<long> InspectAsync(
        IReadOnlyList<ResourceFile> files,
        string targetRoot,
        DownloadResume resume,
        TransferProgress progress,
        CancellationToken cancellationToken,
        int parallelism = DefaultParallelism)
    {
        long existing = 0;
        await Parallel.ForEachAsync(
            files,
            new ParallelOptions { MaxDegreeOfParallelism = parallelism, CancellationToken = cancellationToken },
            async (file, token) =>
            {
                var target = ResourcePaths.Resolve(targetRoot, file.Dest);
                if (IsComplete(file, target))
                {
                    if (resume.TryCountFile(target))
                    {
                        Interlocked.Add(ref existing, file.Size);
                    }

                    return;
                }

                var partPath = target + PartSuffix;
                if (file.Chunks.Count == 0 || !File.Exists(partPath) || !resume.BeginInspect(target))
                {
                    return;
                }

                await using var stream = FileHash.OpenRead(partPath);
                for (var i = 0; i < file.Chunks.Count; i++)
                {
                    var chunk = file.Chunks[i];
                    var intact = chunk.End < stream.Length
                        && await FileHash.Md5Async(stream, chunk.Start, chunk.Length, token) == chunk.Md5;
                    progress.AddExisting(chunk.Length);
                    if (intact && resume.TryCountChunk(target, i))
                    {
                        Interlocked.Add(ref existing, chunk.Length);
                    }
                }
            });
        return existing;
    }

    public async Task DownloadAsync(
        ResourceFile file,
        string baseUrl,
        CdnPool cdns,
        string targetPath,
        TransferProgress progress,
        CancellationToken cancellationToken,
        DownloadResume? resume = null)
    {
        resume ??= new DownloadResume();

        // 目标文件只会在核对通过后出现，大小对就当作已完成
        if (IsComplete(file, targetPath))
        {
            if (resume.TryCountFile(targetPath))
            {
                progress.AddExisting(file.Size);
            }

            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
        for (var attempt = 1; ; attempt++)
        {
            var cdn = cdns.Current;
            var url = ResourceUrls.Build(cdn, baseUrl, file.Dest);
            try
            {
                if (file.Chunks.Count > 0)
                {
                    await DownloadChunkedAsync(file, url, targetPath, progress, resume, cancellationToken);
                }
                else
                {
                    await DownloadWholeAsync(file, url, targetPath, progress, cancellationToken);
                }

                return;
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested && ResourceErrors.IsRetryable(e))
            {
                cdns.ReportFailure(cdn);
                if (attempt >= MaxAttempts)
                {
                    throw new ResourceTaskException(ResourceErrors.Classify(e), file.Dest, e);
                }
            }

            await _delay(RetryDelays[Math.Min(attempt, RetryDelays.Length) - 1], cancellationToken);
        }
    }

    private async Task DownloadWholeAsync(
        ResourceFile file, string url, string targetPath, TransferProgress progress, CancellationToken cancellationToken)
    {
        var partPath = targetPath + PartSuffix;
        var counted = new StrongBox<long>();
        try
        {
            using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();

            using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            await using (var output = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, true))
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
            {
                await CopyAsync(input, output, md5, long.MaxValue, counted, progress, cancellationToken);
            }

            if (counted.Value != file.Size || Convert.ToHexStringLower(md5.GetHashAndReset()) != file.Md5)
            {
                throw new ResourceVerifyException($"文件核对不通过：{file.Dest}");
            }

            File.Move(partPath, targetPath, overwrite: true);
        }
        catch
        {
            progress.AddDownloaded(-counted.Value);
            TryDelete(partPath);
            throw;
        }
    }

    // 已计入的块直接跳过；同一个文件只在第一次进入时核对已有的块，重试时不再核对
    private async Task DownloadChunkedAsync(
        ResourceFile file,
        string url,
        string targetPath,
        TransferProgress progress,
        DownloadResume resume,
        CancellationToken cancellationToken)
    {
        var partPath = targetPath + PartSuffix;
        var checkExisting = resume.BeginInspect(targetPath) && File.Exists(partPath);

        await using (var output = new FileStream(partPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, BufferSize, true))
        {
            if (output.Length != file.Size)
            {
                output.SetLength(file.Size);
            }

            for (var i = 0; i < file.Chunks.Count; i++)
            {
                var chunk = file.Chunks[i];
                if (resume.IsChunkCounted(targetPath, i))
                {
                    continue;
                }

                if (checkExisting && await FileHash.Md5Async(output, chunk.Start, chunk.Length, cancellationToken) == chunk.Md5)
                {
                    resume.TryCountChunk(targetPath, i);
                    progress.AddExisting(chunk.Length);
                    continue;
                }

                await DownloadChunkAsync(chunk, url, output, progress, cancellationToken);
                resume.TryCountChunk(targetPath, i);
            }
        }

        File.Move(partPath, targetPath, overwrite: true);
    }

    private async Task DownloadChunkAsync(
        FileChunk chunk, string url, FileStream output, TransferProgress progress, CancellationToken cancellationToken)
    {
        var counted = new StrongBox<long>();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Range = new RangeHeaderValue(chunk.Start, chunk.End);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            if (response.StatusCode != HttpStatusCode.PartialContent
                || response.Content.Headers.ContentRange is not { From: { } from }
                || from != chunk.Start)
            {
                throw new HttpRequestException($"服务器没有按范围返回：{chunk.Start}-{chunk.End}");
            }

            using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            output.Position = chunk.Start;
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
            {
                await CopyAsync(input, output, md5, chunk.Length, counted, progress, cancellationToken);
            }

            if (counted.Value != chunk.Length || Convert.ToHexStringLower(md5.GetHashAndReset()) != chunk.Md5)
            {
                throw new ResourceVerifyException($"分块核对不通过：{chunk.Start}-{chunk.End}");
            }
        }
        catch
        {
            progress.AddDownloaded(-counted.Value);
            throw;
        }
    }

    // 边读边写边算 MD5，写入的字节数记在 counted；每次读超过卡住时限就放弃
    private async Task CopyAsync(
        Stream input,
        Stream output,
        IncrementalHash md5,
        long limit,
        StrongBox<long> counted,
        TransferProgress progress,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[BufferSize];
        while (counted.Value < limit)
        {
            int read;
            using (var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                stall.CancelAfter(_stallTimeout);
                try
                {
                    read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, limit - counted.Value)), stall.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException("下载卡住");
                }
            }

            if (read == 0)
            {
                break;
            }

            if (_throttle is not null)
            {
                await _throttle.WaitAsync(read, cancellationToken);
            }

            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            md5.AppendData(buffer, 0, read);
            counted.Value += read;
            progress.AddDownloaded(read);
        }
    }

    private static bool IsComplete(ResourceFile file, string targetPath) =>
        File.Exists(targetPath) && new FileInfo(targetPath).Length == file.Size;

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
