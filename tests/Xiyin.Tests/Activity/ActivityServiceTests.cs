using System.Net;
using Xiyin.Core.Activity;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Activity;

public sealed class ActivityServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task 六小时内不重新获取_重启后继续用本机的()
    {
        var handler = Handler(ActivitySamples.Page);
        var service = Service(handler);

        Assert.Null(service.Get());
        Assert.True(await service.RefreshIfStaleAsync());
        Assert.False(await service.RefreshIfStaleAsync());
        Assert.Equal(4, service.Get()?.Events.Count);

        var restarted = Service(handler);
        Assert.Equal(4, restarted.Get()?.Events.Count);
        Assert.False(await restarted.RefreshIfStaleAsync());
        Assert.Single(handler.RequestedUrls);

        _time.Now += ActivityService.MaxAge;
        Assert.True(await restarted.RefreshIfStaleAsync());
    }

    [Fact]
    public async Task 获取失败_继续用上次的_隔10分钟才再试()
    {
        await Service(Handler(ActivitySamples.Page)).RefreshIfStaleAsync();
        _time.Now += ActivityService.MaxAge;
        var broken = Handler("{\"code\":500}");
        var service = Service(broken);

        Assert.False(await service.RefreshIfStaleAsync());
        Assert.False(await service.RefreshIfStaleAsync());
        Assert.Single(broken.RequestedUrls);
        Assert.Equal(4, service.Get()?.Events.Count);

        _time.Now += ActivityService.RetryAfter;
        await service.RefreshIfStaleAsync();
        Assert.Equal(2, broken.RequestedUrls.Count);
    }

    private ActivityService Service(FakeHttpHandler handler) =>
        new(new HttpClient(handler), Path.Combine(_root, "cache", "activity.json"), _time);

    private static FakeHttpHandler Handler(string body) => new(new() { [ActivityService.Url] = (HttpStatusCode.OK, body) });
}
