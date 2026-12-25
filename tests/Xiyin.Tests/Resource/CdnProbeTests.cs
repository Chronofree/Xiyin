using Xiyin.Core.Resource;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class CdnProbeTests
{
    private const string BaseUrl = "pkg/";
    private static readonly string[] Cdns = ["https://a.example/", "https://b.example/", "https://c.example/"];
    private static readonly ResourceFile Sample = new("Client/big.pak", "00", 1000, []);

    private readonly FakeFileServer _server = new();

    public CdnProbeTests()
    {
        foreach (var cdn in Cdns)
        {
            _server.Files[ResourceUrls.Build(cdn, BaseUrl, Sample.Dest)] = new byte[1000];
        }
    }

    private Task<IReadOnlyList<CdnSpeed>> MeasureAsync(CancellationToken token = default) =>
        new CdnProbe(new HttpClient(_server), TimeSpan.FromMilliseconds(200)).MeasureAsync(Cdns, BaseUrl, Sample, token);

    [Fact]
    public async Task 每个节点请求一次开头_出错和没数据的是0()
    {
        _server.FailingHosts.Add("a.example");
        _server.StallingHosts.Add("b.example");

        var speeds = await MeasureAsync();

        Assert.Equal(Cdns, speeds.Select(s => s.Url));
        Assert.Equal(0, speeds[0].BytesPerSecond);
        Assert.Equal(0, speeds[1].BytesPerSecond);
        Assert.True(speeds[2].BytesPerSecond > 0);
        Assert.Equal(3, _server.Requests.Count);
        Assert.All(_server.Requests, r =>
        {
            var range = r.Range!.Ranges.Single();
            Assert.Equal(0, range.From);
            Assert.Equal(999, range.To);
        });
    }

    [Fact]
    public async Task 建立连接和刚开始提速的时间不算()
    {
        // 每次给 64 KB：前 4 次各 0.3 秒，之后各 0.05 秒
        const int block = 64 * 1024;
        var file = new ResourceFile("Client/warm.pak", "00", 16 * block, []);
        _server.Files[ResourceUrls.Build(Cdns[0], BaseUrl, file.Dest)] = new byte[file.Size];
        var time = new ManualTimeProvider(DateTimeOffset.UnixEpoch);
        var reads = 0;
        _server.Reading = _ => time.Now += TimeSpan.FromSeconds(++reads <= 4 ? 0.3 : 0.05);

        var speeds = await new CdnProbe(new HttpClient(_server), time: time).MeasureAsync([Cdns[0]], BaseUrl, file, default);

        // 稳定后每秒 1.25 MB；连提速阶段一起算只有一半
        Assert.InRange(Assert.Single(speeds).BytesPerSecond, 1_100_000, 1_400_000);
    }

    [Fact]
    public async Task 暂停或取消_直接停止()
    {
        _server.StallingHosts.Add("a.example");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => MeasureAsync(cancellation.Token));
    }
}
