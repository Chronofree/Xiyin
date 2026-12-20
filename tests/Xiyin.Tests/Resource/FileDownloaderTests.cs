using System.Security.Cryptography;
using Xiyin.Core.Resource;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class FileDownloaderTests : IDisposable
{
    private const string BaseUrl = "pkg/zip/";
    private static readonly string[] Cdns = ["https://a.example/", "https://b.example/"];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeFileServer _server = new();
    private readonly CdnPool _cdns = new(Cdns);
    private readonly byte[] _small = Bytes(1000, 1);
    private readonly byte[] _big = Bytes(3000, 2);
    private readonly ResourceFile _smallFile;
    private readonly ResourceFile _bigFile;
    private readonly List<TimeSpan> _delays = [];

    public FileDownloaderTests()
    {
        Directory.CreateDirectory(_root);
        _smallFile = new ResourceFile("Client/My File.bin", Md5(_small), _small.Length, []);
        _bigFile = new ResourceFile(
            "Client/Paks/big.pak",
            Md5(_big),
            _big.Length,
            [
                new FileChunk(0, 999, Md5(_big[..1000])),
                new FileChunk(1000, 1999, Md5(_big[1000..2000])),
                new FileChunk(2000, 2999, Md5(_big[2000..])),
            ]);
        Serve(_smallFile, _small);
        Serve(_bigFile, _big);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private FileDownloader Create(TimeSpan? stall = null) => new(new HttpClient(_server), stall, (span, _) =>
    {
        lock (_delays)
        {
            _delays.Add(span);
        }

        return Task.CompletedTask;
    });

    private TransferProgress NewProgress(long total) => new(total, TimeProvider.System);

    private string TargetOf(ResourceFile file) => ResourcePaths.Resolve(_root, file.Dest);

    private void Serve(ResourceFile file, byte[] data)
    {
        foreach (var cdn in Cdns)
        {
            _server.Files[ResourceUrls.Build(cdn, BaseUrl, file.Dest)] = data;
        }
    }

    private static byte[] Bytes(int length, int seed)
    {
        var data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    private static string Md5(byte[] data) => Convert.ToHexStringLower(MD5.HashData(data));

    [Fact]
    public async Task 整个下载_核对通过后才出现目标文件()
    {
        var progress = NewProgress(_small.Length);

        await Create().DownloadAsync(_smallFile, BaseUrl, _cdns, TargetOf(_smallFile), progress, default);

        Assert.Equal(_small, File.ReadAllBytes(TargetOf(_smallFile)));
        Assert.False(File.Exists(TargetOf(_smallFile) + FileDownloader.PartSuffix));
        Assert.Equal(_small.Length, progress.DoneBytes);
        Assert.Equal("https://a.example/pkg/zip/Client/My%20File.bin", _server.Requests.Single().Url);
        Assert.Empty(_delays);
    }

    [Fact]
    public async Task 目标文件已存在且大小相同_不再下载()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(TargetOf(_smallFile))!);
        File.WriteAllBytes(TargetOf(_smallFile), _small);
        var progress = NewProgress(_small.Length);

        await Create().DownloadAsync(_smallFile, BaseUrl, _cdns, TargetOf(_smallFile), progress, default);

        Assert.Empty(_server.Requests);
        Assert.Equal(_small.Length, progress.DoneBytes);
    }

    [Fact]
    public async Task 大文件按块下载_每块一个范围请求()
    {
        await Create().DownloadAsync(_bigFile, BaseUrl, _cdns, TargetOf(_bigFile), NewProgress(_big.Length), default);

        Assert.Equal(_big, File.ReadAllBytes(TargetOf(_bigFile)));
        Assert.Equal(
            new long?[] { 0, 1000, 2000 },
            _server.Requests.Select(r => r.Range!.Ranges.Single().From));
    }

    [Fact]
    public async Task 续传_已下载的块核对通过就跳过()
    {
        var partial = (byte[])_big.Clone();
        partial[1500] ^= 0xFF;   // 第二块坏了
        Directory.CreateDirectory(Path.GetDirectoryName(TargetOf(_bigFile))!);
        File.WriteAllBytes(TargetOf(_bigFile) + FileDownloader.PartSuffix, partial);
        var progress = NewProgress(_big.Length);

        await Create().DownloadAsync(_bigFile, BaseUrl, _cdns, TargetOf(_bigFile), progress, default);

        Assert.Equal(_big, File.ReadAllBytes(TargetOf(_bigFile)));
        Assert.Equal(1000, _server.Requests.Single().Range!.Ranges.Single().From);
        Assert.Equal(_big.Length, progress.DoneBytes);
    }

    [Fact]
    public async Task 分块中途出错重试_已下载的块不重复计数()
    {
        var calls = 0;
        _server.Tamper = data =>
        {
            // 第二次请求（第二块）内容不对，之后正常
            if (Interlocked.Increment(ref calls) != 2)
            {
                return data;
            }

            var copy = (byte[])data.Clone();
            copy[1500] ^= 0xFF;
            return copy;
        };
        var progress = NewProgress(_big.Length);

        await Create().DownloadAsync(_bigFile, BaseUrl, _cdns, TargetOf(_bigFile), progress, default);

        Assert.Equal(_big, File.ReadAllBytes(TargetOf(_bigFile)));
        Assert.Equal(
            new long?[] { 0, 1000, 1000, 2000 },
            _server.Requests.Select(r => r.Range!.Ranges.Single().From));
        Assert.Equal(_big.Length, progress.DoneBytes);
    }

    [Fact]
    public async Task 续传前核对_返回已有字节_下载时不再核对也不重复计数()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(TargetOf(_smallFile))!);
        File.WriteAllBytes(TargetOf(_smallFile), _small);
        var partial = (byte[])_big.Clone();
        partial[1500] ^= 0xFF;
        Directory.CreateDirectory(Path.GetDirectoryName(TargetOf(_bigFile))!);
        File.WriteAllBytes(TargetOf(_bigFile) + FileDownloader.PartSuffix, partial);
        IReadOnlyList<ResourceFile> files = [_smallFile, _bigFile];
        var resume = new DownloadResume();
        var downloader = Create();

        Assert.Equal(_big.Length, FileDownloader.PartialBytes(files, _root));
        var checking = NewProgress(_big.Length);
        var existing = await downloader.InspectAsync(files, _root, resume, checking, default);

        Assert.Equal(_small.Length + 2000, existing);
        Assert.Equal(_big.Length, checking.DoneBytes);
        Assert.Empty(_server.Requests);

        var progress = NewProgress(files.Sum(f => f.Size));
        progress.AddExisting(existing);
        await downloader.DownloadAllAsync(files, BaseUrl, _cdns, _root, progress, default, resume: resume);

        Assert.Equal(_big, File.ReadAllBytes(TargetOf(_bigFile)));
        Assert.Equal(1000, _server.Requests.Single().Range!.Ranges.Single().From);
        Assert.Equal(progress.TotalBytes, progress.DoneBytes);
    }

    [Fact]
    public void 没有未完成的分块文件_不需要核对()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(TargetOf(_smallFile))!);
        File.WriteAllBytes(TargetOf(_smallFile) + FileDownloader.PartSuffix, _small);

        Assert.Equal(0, FileDownloader.PartialBytes([_smallFile, _bigFile], _root));
    }

    [Fact]
    public async Task 内容不对_重试3次后报核对失败_不留下文件()
    {
        _server.Tamper = data =>
        {
            var copy = (byte[])data.Clone();
            copy[0] ^= 0xFF;
            return copy;
        };
        var progress = NewProgress(_small.Length);

        var error = await Assert.ThrowsAsync<ResourceTaskException>(() =>
            Create().DownloadAsync(_smallFile, BaseUrl, _cdns, TargetOf(_smallFile), progress, default));

        Assert.Equal(ResourceError.VerifyFailed, error.Error);
        Assert.Equal(_smallFile.Dest, error.Detail);
        Assert.Equal(FileDownloader.MaxAttempts, _server.Requests.Count);
        Assert.Equal(FileDownloader.RetryDelays, _delays);
        Assert.False(File.Exists(TargetOf(_smallFile)));
        Assert.False(File.Exists(TargetOf(_smallFile) + FileDownloader.PartSuffix));
        Assert.Equal(0, progress.DoneBytes);
    }

    [Fact]
    public async Task 第一个服务器连不上_换下一个()
    {
        _server.FailingHosts.Add("a.example");

        await Create().DownloadAsync(_smallFile, BaseUrl, _cdns, TargetOf(_smallFile), NewProgress(_small.Length), default);

        Assert.True(File.Exists(TargetOf(_smallFile)));
        Assert.Equal("https://b.example/", _cdns.Current);
        Assert.Equal(2, _server.Requests.Count);
        Assert.Equal(new[] { TimeSpan.FromSeconds(2) }, _delays);
    }

    [Fact]
    public async Task 下载卡住_换下一个服务器()
    {
        _server.StallingHosts.Add("a.example");

        await Create(TimeSpan.FromMilliseconds(100))
            .DownloadAsync(_smallFile, BaseUrl, _cdns, TargetOf(_smallFile), NewProgress(_small.Length), default);

        Assert.Equal(_small, File.ReadAllBytes(TargetOf(_smallFile)));
        Assert.Equal("https://b.example/", _cdns.Current);
    }

    [Fact]
    public async Task 服务器不按范围返回_报网络错误()
    {
        _server.IgnoreRange = true;

        var error = await Assert.ThrowsAsync<ResourceTaskException>(() =>
            Create().DownloadAsync(_bigFile, BaseUrl, _cdns, TargetOf(_bigFile), NewProgress(_big.Length), default));

        Assert.Equal(ResourceError.Network, error.Error);
        Assert.False(File.Exists(TargetOf(_bigFile)));
    }

    [Fact]
    public async Task 取消_直接停止不重试()
    {
        _server.StallingHosts.Add("a.example");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Create().DownloadAsync(_smallFile, BaseUrl, _cdns, TargetOf(_smallFile), NewProgress(_small.Length), cancellation.Token));

        Assert.Single(_server.Requests);
        Assert.Equal("https://a.example/", _cdns.Current);
    }

    [Fact]
    public async Task 限速时_下载前等待限额()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UnixEpoch);
        var waits = new List<TimeSpan>();
        var throttle = new DownloadThrottle(time, (span, _) =>
        {
            waits.Add(span);
            time.Now += span;
            return Task.CompletedTask;
        })
        {
            Limit = 500,
        };
        var downloader = new FileDownloader(new HttpClient(_server), throttle: throttle);

        await downloader.DownloadAsync(_smallFile, BaseUrl, _cdns, TargetOf(_smallFile), NewProgress(_small.Length), default);

        Assert.Equal(_small, File.ReadAllBytes(TargetOf(_smallFile)));
        Assert.NotEmpty(waits);
        Assert.True(time.Now - DateTimeOffset.UnixEpoch >= TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task 批量下载_全部完成_进度合计()
    {
        var files = new List<ResourceFile>();
        for (var i = 0; i < 6; i++)
        {
            var data = Bytes(500 + i, 10 + i);
            var file = new ResourceFile($"Client/batch/{i}.bin", Md5(data), data.Length, []);
            Serve(file, data);
            files.Add(file);
        }

        var progress = NewProgress(files.Sum(f => f.Size));

        await Create().DownloadAllAsync(files, BaseUrl, _cdns, _root, progress, default);

        Assert.All(files, f => Assert.True(File.Exists(TargetOf(f))));
        Assert.Equal(progress.TotalBytes, progress.DoneBytes);
    }
}
