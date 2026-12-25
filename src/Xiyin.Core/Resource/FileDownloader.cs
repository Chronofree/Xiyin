using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Xiyin.Core.Net;

namespace Xiyin.Core.Resource;

// 下载单个文件：先写到“文件名.xydl”，核对通过后改名；暂停后从断开的位置接着下
public sealed class FileDownloader
{
    public const int MaxAttempts = 3;
    public const int DefaultParallelism = 4;
    public const string PartSuffix = ".xydl";

    // 要下载的超过这么多才先测速
    public const long DefaultProbeThreshold = 256 * 1024 * 1024;

    private const int BufferSize = 256 * 1024;

    // 第 1、2 次失败后分别等这么久再试，避免连续请求
    public static readonly TimeSpan[] RetryDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5)];

    private readonly HttpClient _http;
    private readonly TimeSpan _stallTimeout;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly DownloadThrottle? _throttle;
    private readonly long _probeThreshold;
    private readonly CdnProbe _probe;

    public FileDownloader(
        HttpClient http,
        TimeSpan? stallTimeout = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        DownloadThrottle? throttle = null,
        long probeThreshold = DefaultProbeThreshold)
    {
        _http = http;
        _stallTimeout = stallTimeout ?? TimeSpan.FromSeconds(15);
        _delay = delay ?? ((span, token) => Task.Delay(span, token));
        _throttle = throttle;
        _probeThreshold = probeThreshold;
        _probe = new CdnProbe(http);
    }

    // 限速时不测速，也不按速度换节点
    private bool IsThrottled => _throttle is { Limit: > 0 };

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

    public async Task DownloadAllAsync(
        IReadOnlyList<ResourceFile> files,
        string baseUrl,
        CdnPool cdns,
        string targetRoot,
        TransferProgress progress,
        CancellationToken cancellationToken,
        int parallelism = DefaultParallelism,
        DownloadResume? resume = null)
    {
        await RankAsync(files, baseUrl, cdns, targetRoot, cancellationToken);
        var shared = resume ?? new DownloadResume();
        await Parallel.ForEachAsync(
            files,
            new ParallelOptions { MaxDegreeOfParallelism = parallelism, CancellationToken = cancellationToken },
            async (file, token) => await DownloadAsync(
                file, baseUrl, cdns, ResourcePaths.Resolve(targetRoot, file.Dest), progress, token, shared));
    }

    // 每个任务第一次下载较多内容前测一次速，用其中最大的文件
    private async Task RankAsync(
        IReadOnlyList<ResourceFile> files, string baseUrl, CdnPool cdns, string targetRoot, CancellationToken cancellationToken)
    {
        if (!cdns.NeedsRanking || IsThrottled)
        {
            return;
        }

        var missing = files.Where(f => !IsComplete(f, ResourcePaths.Resolve(targetRoot, f.Dest))).ToList();
        if (missing.MaxBy(f => f.Size) is { Size: > 0 } sample && missing.Sum(f => f.Size) >= _probeThreshold)
        {
            cdns.Rank(await _probe.MeasureAsync(cdns.All, baseUrl, sample, cancellationToken));
        }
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
    // 暂停时没下完的那一块先按记下的位置算，下完整块时再核对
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
                if (!File.Exists(partPath) || !resume.BeginInspect(target))
                {
                    return;
                }

                var position = DownloadPosition.Read(partPath);
                if (file.Chunks.Count == 0)
                {
                    CountPartial(0, file.Size);
                    return;
                }

                await using var stream = FileHash.OpenRead(partPath);
                for (var i = 0; i < file.Chunks.Count; i++)
                {
                    var chunk = file.Chunks[i];
                    if (CountPartial(i, chunk.Length))
                    {
                        progress.AddExisting(chunk.Length);
                        continue;
                    }

                    var intact = chunk.End < stream.Length
                        && await FileHash.Md5Async(stream, chunk.Start, chunk.Length, token) == chunk.Md5;
                    progress.AddExisting(chunk.Length);
                    if (intact && resume.TryCountChunk(target, i))
                    {
                        Interlocked.Add(ref existing, chunk.Length);
                    }
                }

                bool CountPartial(int block, long length)
                {
                    var bytes = DownloadPosition.BytesOf(position, block, length);
                    if (bytes == 0)
                    {
                        return false;
                    }

                    resume.CountPartial(target);
                    Interlocked.Add(ref existing, bytes);
                    return true;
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
        var job = new DownloadJob(file, baseUrl, cdns, targetPath, progress, resume);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (file.Chunks.Count > 0)
                {
                    await DownloadChunkedAsync(job, cancellationToken);
                }
                else
                {
                    await DownloadWholeAsync(job, cancellationToken);
                }

                return;
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested && ResourceErrors.IsRetryable(e))
            {
                if (attempt >= MaxAttempts)
                {
                    throw new ResourceTaskException(ResourceErrors.Classify(e), file.Dest, e);
                }
            }

            await _delay(RetryDelays[Math.Min(attempt, RetryDelays.Length) - 1], cancellationToken);
        }
    }

    private async Task DownloadWholeAsync(DownloadJob job, CancellationToken cancellationToken)
    {
        var file = job.File;
        var resumed = DownloadPosition.BytesOf(DownloadPosition.Read(job.PartPath), 0, file.Size);
        try
        {
            await using (var output = new FileStream(
                job.PartPath, resumed > 0 ? FileMode.Open : FileMode.Create, FileAccess.ReadWrite, FileShare.None, BufferSize, true))
            {
                await DownloadBlockAsync(job, new Block(0, 0, file.Size, file.Md5, IsWhole: true), resumed, output, cancellationToken);
            }

            File.Move(job.PartPath, job.TargetPath, overwrite: true);
        }
        catch when (!cancellationToken.IsCancellationRequested)
        {
            SafeFile.TryDelete(job.PartPath);
            throw;
        }
    }

    // 已计入的块直接跳过；同一个文件只在第一次进入时核对已有的块，重试时不再核对
    private async Task DownloadChunkedAsync(DownloadJob job, CancellationToken cancellationToken)
    {
        var file = job.File;
        var checkExisting = job.Resume.BeginInspect(job.TargetPath) && File.Exists(job.PartPath);
        var position = DownloadPosition.Read(job.PartPath);

        await using (var output = new FileStream(job.PartPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, BufferSize, true))
        {
            if (output.Length != file.Size)
            {
                output.SetLength(file.Size);
            }

            for (var i = 0; i < file.Chunks.Count; i++)
            {
                var chunk = file.Chunks[i];
                if (job.Resume.IsChunkCounted(job.TargetPath, i))
                {
                    continue;
                }

                var resumed = DownloadPosition.BytesOf(position, i, chunk.Length);
                if (resumed == 0
                    && checkExisting
                    && await FileHash.Md5Async(output, chunk.Start, chunk.Length, cancellationToken) == chunk.Md5)
                {
                    job.Resume.TryCountChunk(job.TargetPath, i);
                    job.Progress.AddExisting(chunk.Length);
                    continue;
                }

                await DownloadBlockAsync(
                    job, new Block(i, chunk.Start, chunk.Length, chunk.Md5, IsWhole: false), resumed, output, cancellationToken);
                job.Resume.TryCountChunk(job.TargetPath, i);
            }
        }

        File.Move(job.PartPath, job.TargetPath, overwrite: true);
    }

    // 下载一块并核对；resumed 是上次暂停前已下载的字节数
    // 暂停时保留已下载的部分和进度，出错时撤回并让后面的下载换节点
    private async Task DownloadBlockAsync(
        DownloadJob job, Block block, long resumed, FileStream output, CancellationToken cancellationToken)
    {
        var state = new TransferState { Counted = resumed };
        try
        {
            using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            if (resumed > 0)
            {
                if (!job.Resume.IsPartialCounted(job.TargetPath))
                {
                    job.Progress.AddExisting(resumed);
                }

                await FileHash.AppendAsync(md5, output, block.Start, resumed, cancellationToken);
            }

            output.Position = block.Start + resumed;
            await FetchAsync(job, block, output, md5, state, cancellationToken);
            if (state.Counted != block.Length || Convert.ToHexStringLower(md5.GetHashAndReset()) != block.Md5)
            {
                throw new ResourceVerifyException($"核对不通过：{job.File.Dest} {block.Start}-{block.End}");
            }

            if (resumed > 0)
            {
                DownloadPosition.Clear(job.PartPath);
            }
        }
        catch (Exception e)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                DownloadPosition.Save(job.PartPath, block.Index, state.Counted);
                throw;
            }

            job.Progress.AddDownloaded(-state.Counted);
            DownloadPosition.Clear(job.PartPath);
            if (ResourceErrors.IsRetryable(e))
            {
                job.Cdns.ReportFailure(state.Cdn);
            }

            throw;
        }
    }

    // 下载这一块还缺的部分；中途换节点时从断开的位置接着下
    private async Task FetchAsync(
        DownloadJob job, Block block, Stream output, IncrementalHash md5, TransferState state, CancellationToken cancellationToken)
    {
        while (state.Counted < block.Length)
        {
            state.Cdn = job.Cdns.Current;
            var from = block.Start + state.Counted;
            var partial = !block.IsWhole || state.Counted > 0;
            using var request = new HttpRequestMessage(HttpMethod.Get, ResourceUrls.Build(state.Cdn, job.BaseUrl, job.File.Dest));
            if (partial)
            {
                request.Headers.Range = new RangeHeaderValue(from, block.End);
            }

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            if (partial
                && (response.StatusCode != HttpStatusCode.PartialContent
                    || response.Content.Headers.ContentRange is not { From: { } actual }
                    || actual != from))
            {
                throw new HttpRequestException($"服务器没有按范围返回：{from}-{block.End}");
            }

            await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
            if (!await CopyAsync(job, input, output, md5, block.Length, state, cancellationToken))
            {
                return;
            }
        }
    }

    // 边读边写边算 MD5，写入的字节数记在 state；每次读超过卡住时限就放弃
    // 返回 true 表示还没下完、但这个节点太慢已被换掉
    private async Task<bool> CopyAsync(
        DownloadJob job,
        Stream input,
        Stream output,
        IncrementalHash md5,
        long length,
        TransferState state,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[BufferSize];
        while (state.Counted < length)
        {
            int read;
            using (var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                stall.CancelAfter(_stallTimeout);
                try
                {
                    read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, length - state.Counted)), stall.Token);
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
            state.Counted += read;
            job.Progress.AddDownloaded(read);
            if (!IsThrottled && job.Cdns.ReportBytes(state.Cdn, read) && state.Counted < length)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsComplete(ResourceFile file, string targetPath) =>
        File.Exists(targetPath) && new FileInfo(targetPath).Length == file.Size;

    private sealed record DownloadJob(
        ResourceFile File, string BaseUrl, CdnPool Cdns, string TargetPath, TransferProgress Progress, DownloadResume Resume)
    {
        public string PartPath => TargetPath + PartSuffix;
    }

    // 文件里的一块；IsWhole：整个文件不分块，第一次请求不带范围
    private sealed record Block(int Index, long Start, long Length, string Md5, bool IsWhole)
    {
        public long End => Start + Length - 1;
    }

    // 这一块已写入的字节数，和正在用的节点
    private sealed class TransferState
    {
        public long Counted { get; set; }

        public string Cdn { get; set; } = "";
    }
}
