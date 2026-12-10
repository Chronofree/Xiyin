using System.Net;
using Xiyin.Core.Game;
using Xiyin.Core.Resource;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class ResourceCheckServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 15, 0, 0, TimeSpan.FromHours(8));
    private const string GameDir = @"D:\Games\Wuthering Waves Game";

    private readonly InMemorySettingStore _settings = new();
    private readonly ManualTimeProvider _time = new(Now);
    private readonly List<TimeSpan> _delays = [];

    private FakeHttpHandler _handler = new(new()
    {
        [ResourceEndpoints.IndexUrl] = (HttpStatusCode.OK, ResourceSamples.Index),
    });

    private ResourceCheckService Create(string? directory = GameDir, params ResourceBundle[] bundles)
    {
        var installs = new GameInstallStore(new FakeGameLocator(directory), _settings, new FakeResourceBundleReader(bundles));
        var source = new ResourceIndexSource(new HttpClient(_handler), (span, _) =>
        {
            _delays.Add(span);
            return Task.CompletedTask;
        });
        return new ResourceCheckService(installs, _settings, source, _time);
    }

    private ResourceCheckService CreateUhd(string version) => Create(GameDir, new ResourceBundle("UHD", "uhd", version));

    [Fact]
    public async Task 有新版本_返回更新计划()
    {
        var result = await CreateUhd("3.7.1").CheckAsync();

        Assert.Equal(ResourceCheckState.UpdateAvailable, result.State);
        Assert.Equal("UHD", result.Bundle);
        Assert.Equal("3.8.0", result.TargetVersion);
        Assert.Equal(Now, result.CheckedAt);
    }

    [Fact]
    public async Task 装了多个包体_一起检查_不看启动设置()
    {
        _settings.Set(SettingKeys.LaunchBundle, "UHD");
        var service = Create(GameDir, new ResourceBundle("UHD", "uhd", "3.8.0"), new ResourceBundle("HD", "hd", "3.7.1"));

        var result = await service.CheckAsync();

        Assert.Equal("UHD,HD", result.Bundle);
        Assert.Equal("3.7.1", result.LocalVersion);
        Assert.Equal(ResourceCheckState.UpdateAvailable, result.State);
    }

    [Fact]
    public async Task 找不到游戏_不联网()
    {
        var result = await Create(directory: null).CheckAsync();

        Assert.Equal(ResourceCheckState.GameNotFound, result.State);
        Assert.Empty(_handler.RequestedUrls);
    }

    [Fact]
    public async Task 没有包体版本_不联网()
    {
        var result = await Create(GameDir, new ResourceBundle("UHD", "uhd")).CheckAsync();

        Assert.Equal(ResourceCheckState.BundleUnknown, result.State);
        Assert.Empty(_handler.RequestedUrls);
    }

    [Fact]
    public async Task 连不上_重试3次后返回失败()
    {
        _handler = new FakeHttpHandler([]) { FailFirst = 10 };

        var result = await CreateUhd("3.8.0").CheckAsync();

        Assert.Equal(ResourceCheckState.Failed, result.State);
        Assert.Equal("3.8.0", result.LocalVersion);
        Assert.Equal(3, _handler.RequestedUrls.Count);
        Assert.Equal(2, _delays.Count);
    }

    [Fact]
    public async Task 第一次失败_重试成功()
    {
        _handler = new FakeHttpHandler(new()
        {
            [ResourceEndpoints.IndexUrl] = (HttpStatusCode.OK, ResourceSamples.Index),
        })
        { FailFirst = 1 };

        var result = await CreateUhd("3.8.0").CheckAsync();

        Assert.Equal(ResourceCheckState.UpToDate, result.State);
        Assert.Equal(2, _handler.RequestedUrls.Count);
    }

    [Fact]
    public async Task 返回内容不是清单_不重试_返回失败()
    {
        _handler = new FakeHttpHandler(new()
        {
            [ResourceEndpoints.IndexUrl] = (HttpStatusCode.OK, "<html></html>"),
        });

        var result = await CreateUhd("3.8.0").CheckAsync();

        Assert.Equal(ResourceCheckState.Failed, result.State);
        Assert.Single(_handler.RequestedUrls);
    }

    [Fact]
    public async Task 结果保存在设置里_重新打开后能读回()
    {
        await CreateUhd("3.7.1").CheckAsync();

        var last = CreateUhd("3.7.1").Last!;

        Assert.Equal(ResourceCheckState.UpdateAvailable, last.State);
        Assert.Equal("3.8.0", last.TargetVersion);
        Assert.Equal(9123456789 + 4989783749, last.DownloadBytes);
        Assert.Equal(Now, last.CheckedAt);
    }

    [Fact]
    public async Task 是否需要检查_按间隔和上次结果判断()
    {
        var service = CreateUhd("3.8.0");
        Assert.True(service.NeedsCheck(ResourceCheckService.PageInterval));

        await service.CheckAsync();
        Assert.False(service.NeedsCheck(ResourceCheckService.PageInterval));

        _time.Now = Now.AddMinutes(10);
        Assert.True(service.NeedsCheck(ResourceCheckService.PageInterval));
        Assert.False(service.NeedsCheck(ResourceCheckService.HomeInterval));
    }

    [Fact]
    public async Task 上次失败_马上可以再检查()
    {
        _handler = new FakeHttpHandler([]) { FailFirst = 10 };
        var service = CreateUhd("3.8.0");

        await service.CheckAsync();

        Assert.True(service.NeedsCheck(ResourceCheckService.PageInterval));
    }

    [Fact]
    public async Task 同时检查两次_只请求一次()
    {
        var service = CreateUhd("3.8.0");
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _handler.Gate = gate.Task;

        var first = service.CheckAsync();
        var second = service.CheckAsync();
        gate.SetResult();
        await Task.WhenAll(first, second);

        Assert.Same(first, second);
        Assert.Single(_handler.RequestedUrls);
    }

    [Fact]
    public void 设置里的内容损坏_当作没检查过()
    {
        _settings.Set(SettingKeys.ResourceLastCheck, "{坏掉的");

        var service = CreateUhd("3.8.0");

        Assert.Null(service.Last);
        Assert.True(service.NeedsCheck(ResourceCheckService.HomeInterval));
    }
}
