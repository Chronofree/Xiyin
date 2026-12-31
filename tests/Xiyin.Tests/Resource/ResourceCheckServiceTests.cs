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

    private IResourceManifestSource? _manifests;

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
        return new ResourceCheckService(installs, _settings, source, _time, _manifests);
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
    public async Task 补丁清单有精简标记_算出精简模式的大小()
    {
        const string excluded = "Client/Saved/Resources/3.8.0/";
        _manifests = new FakeManifests
        {
            // 精简：diff-a 100 + b 400；合成出的 a 1000 是最大的文件
            ["g/3.8.0/common/3.7.1/indexFile.json"] = new PatchManifest(
                [Patch("diff-a", 100), Patch("diff-x", 200), Patch("Client/b.pak", 400, whole: true)],
                [],
                [Group("diff-a", "Client/a.pak", 1000), Group("diff-x", excluded + "x.pak", 3000)],
                [excluded]),

            // 精简：e 600
            ["g/3.8.0/uhd/3.7.1/indexFile.json"] = new PatchManifest(
                [Patch(excluded + "y.pak", 5000, whole: true), Patch("Client/UHD/e.pak", 600, whole: true)],
                [],
                [],
                [excluded]),
        };

        var result = await CreateUhd("3.7.1").CheckAsync();

        Assert.Equal(new MinimalSizes(1100, 2100), result.Minimal);
        Assert.Equal(result.Minimal, ResourceCheckJson.Parse(_settings.Get(SettingKeys.ResourceLastCheck))!.Minimal);
    }

    [Fact]
    public async Task 补丁没变_沿用上次的精简大小_不再读补丁清单()
    {
        var manifests = new FakeManifests
        {
            ["g/3.8.0/common/3.7.1/indexFile.json"] = new PatchManifest(
                [Patch("Client/b.pak", 400, whole: true)], [], [], ["Client/Saved/Resources/3.8.0/"]),
            ["g/3.8.0/uhd/3.7.1/indexFile.json"] = new PatchManifest(
                [Patch("Client/UHD/e.pak", 600, whole: true)], [], [], ["Client/Saved/Resources/3.8.0/"]),
        };
        _manifests = manifests;

        var first = await CreateUhd("3.7.1").CheckAsync();
        Assert.Equal(2, manifests.Calls);

        var second = await CreateUhd("3.7.1").CheckAsync();
        Assert.Equal(2, manifests.Calls);
        Assert.Equal(first.Minimal, second.Minimal);
        Assert.Equal(new MinimalSizes(1000, 1600), second.Minimal);
    }

    [Fact]
    public async Task 补丁清单读不到或没有精简标记_没有精简大小()
    {
        _manifests = new FakeManifests();
        Assert.Null((await CreateUhd("3.7.1").CheckAsync()).Minimal);

        _manifests = new FakeManifests
        {
            ["g/3.8.0/common/3.7.1/indexFile.json"] = new PatchManifest([Patch("Client/b.pak", 400, whole: true)], [], [], []),
            ["g/3.8.0/uhd/3.7.1/indexFile.json"] = new PatchManifest([], [], [], []),
        };
        var result = await CreateUhd("3.7.1").CheckAsync();
        Assert.Equal(ResourceCheckState.UpdateAvailable, result.State);
        Assert.Null(result.Minimal);
    }

    private static PatchFile Patch(string dest, long size, bool whole = false) =>
        new(new ResourceFile(dest, "00", size, []), whole ? "g/zip/" : null);

    private static PatchGroup Group(string diff, string target, long size) =>
        new(diff, [], [new ResourceFile(target, "00", size, [])]);

    // 按补丁清单地址返回；没有的抛出网络错误
    private sealed class FakeManifests : Dictionary<string, PatchManifest>, IResourceManifestSource
    {
        private int _calls;

        public int Calls => _calls;

        public Task<IReadOnlyList<ResourceFile>> GetFilesAsync(
            IReadOnlyList<string> cdns, string indexFile, string? md5, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PatchManifest> GetPatchAsync(
            IReadOnlyList<string> cdns, string indexFile, string? md5, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _calls);
            return TryGetValue(indexFile, out var manifest)
                ? Task.FromResult(manifest)
                : throw new ResourceTaskException(ResourceError.Network, indexFile);
        }
    }

    [Fact]
    public async Task 在别处更新过_按新版本检查()
    {
        Assert.Equal(ResourceCheckState.UpdateAvailable, (await CreateUhd("3.7.1").CheckAsync()).State);

        // 设置里还是 3.7.1，官方记录已是 3.8.0
        var result = await CreateUhd("3.8.0").CheckAsync();

        Assert.Equal("3.8.0", result.LocalVersion);
        Assert.NotEqual(ResourceCheckState.UpdateAvailable, result.State);
    }

    [Fact]
    public async Task 另一个进程先同步了版本_旧结果作废_需要重新检查()
    {
        await CreateUhd("3.7.1").CheckAsync();
        var uhd = new ResourceBundle("UHD", "uhd", "3.8.0");
        Assert.True(new GameInstallStore(new FakeGameLocator(GameDir), _settings, new FakeResourceBundleReader(uhd)).Sync());

        var service = CreateUhd("3.8.0");
        Assert.Null(service.Last);
        Assert.True(service.NeedsCheck(ResourceCheckService.HomeInterval));

        await service.CheckAsync();
        Assert.Equal("3.8.0", service.Last!.LocalVersion);
        Assert.False(service.NeedsCheck(ResourceCheckService.HomeInterval));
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
    public async Task 检查失败_沿用上次成功的结果()
    {
        await CreateUhd("3.7.1").CheckAsync();
        _handler = new FakeHttpHandler([]) { FailFirst = 10 };
        var service = CreateUhd("3.7.1");
        _time.Now = Now.AddMinutes(1);

        var result = await service.CheckAsync();

        Assert.Equal(ResourceCheckState.Failed, result.State);
        Assert.True(service.LastFailed);
        Assert.Equal(ResourceCheckState.UpdateAvailable, service.Last!.State);
        Assert.Equal(Now, service.Last.CheckedAt);
        Assert.True(service.NeedsCheck(ResourceCheckService.PageInterval));
        Assert.Equal(ResourceCheckState.UpdateAvailable, CreateUhd("3.7.1").Last!.State);
    }

    [Fact]
    public async Task 检查失败_本地版本变了_不沿用上次的结果()
    {
        await CreateUhd("3.7.1").CheckAsync();
        _settings.Set(SettingKeys.GameInstallInfo, "");
        _handler = new FakeHttpHandler([]) { FailFirst = 10 };
        var service = CreateUhd("3.8.0");

        await service.CheckAsync();

        Assert.Equal(ResourceCheckState.Failed, service.Last!.State);
        Assert.Equal("3.8.0", service.Last.LocalVersion);
    }

    [Fact]
    public async Task 失败后再次成功_清除失败标记_每次都通知()
    {
        _handler = new FakeHttpHandler(new()
        {
            [ResourceEndpoints.IndexUrl] = (HttpStatusCode.OK, ResourceSamples.Index),
        })
        { FailFirst = 3 };
        var service = CreateUhd("3.8.0");
        var failed = new List<bool>();
        service.Completed += () => failed.Add(service.LastFailed);

        await service.CheckAsync();
        await service.CheckAsync();

        Assert.Equal([true, false], failed);
        Assert.Equal(ResourceCheckState.UpToDate, service.Last!.State);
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

    [Theory]
    [InlineData(ResourceCheckState.UpToDate, "3.8.0", "3.8.0", "检查更新：UpToDate 3.8.0 → 3.8.0")]
    [InlineData(ResourceCheckState.Failed, "3.8.0", null, "检查更新：Failed（当前 3.8.0）")]
    [InlineData(ResourceCheckState.GameNotFound, null, null, "检查更新：GameNotFound")]
    public void 日志结果_没有目标版本时不写箭头(ResourceCheckState state, string? local, string? target, string expected)
    {
        var result = new ResourceCheckResult(state, DateTimeOffset.UnixEpoch, LocalVersion: local, TargetVersion: target);

        Assert.Equal(expected, ResourceCheckService.Describe(result));
    }
}
