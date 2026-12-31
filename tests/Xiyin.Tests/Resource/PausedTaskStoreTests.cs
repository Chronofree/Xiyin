using Xiyin.Core.Game;
using Xiyin.Core.Resource;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class PausedTaskStoreTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly InMemorySettingStore _settings = new();
    private readonly PausedTaskStore _store;
    private readonly GameInstallRequests _requests;
    private readonly StagedDownloads _staged;

    public PausedTaskStoreTests()
    {
        Directory.CreateDirectory(_game);
        _store = new PausedTaskStore(_settings);
        _requests = new GameInstallRequests(_settings);
        _staged = new StagedDownloads(
            new GameInstallStore(new FakeGameLocator(_game), _settings, new ResourceBundleReader()), _requests);
    }

    public void Dispose() => Directory.Delete(_game, recursive: true);

    private static ResourceProgress Progress(
        ResourceOperation operation, ResourceTaskStatus status, string? target = "4.0.0") =>
        new(operation, target, status, ResourceStage.Downloading, new TransferSnapshot(960, 1000, null, null));

    private static void Write(string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "a.pak"), "x");
    }

    private GameInstallInfo Info(string version = "3.8.0") =>
        new(_game, [new ResourceBundle("UHD", "uhd", version)], DateTimeOffset.UnixEpoch);

    [Fact]
    public void 暂停的预下载_记下来_读一次后清除()
    {
        _store.Save(Progress(ResourceOperation.Predownload, ResourceTaskStatus.Paused));

        Assert.Equal(
            new PausedTask(ResourceOperation.Predownload, "4.0.0", ResourceStage.Downloading, 960, 1000),
            _store.Take());
        Assert.Null(_store.Take());
    }

    [Fact]
    public void 因游戏暂停的_记下原因()
    {
        _store.Save(Progress(ResourceOperation.Predownload, ResourceTaskStatus.Paused) with { PausedByGame = true });

        Assert.True(_store.Take()!.ByGame);
    }

    [Fact]
    public void 旧版记录没有原因_当作用户暂停()
    {
        _settings.Set(
            SettingKeys.ResourcePaused,
            """{"operation":"Predownload","target":"4.0.0","stage":"Downloading","done":960,"total":1000}""");

        Assert.Equal(
            new PausedTask(ResourceOperation.Predownload, "4.0.0", ResourceStage.Downloading, 960, 1000),
            _store.Take());
    }

    [Theory]
    [InlineData(ResourceOperation.Update, "4.0.0")]
    [InlineData(ResourceOperation.Repair, "3.8.0")]
    [InlineData(ResourceOperation.Install, null)]
    public void 其他暂停的任务_也记下来(ResourceOperation operation, string? target)
    {
        _store.Save(Progress(operation, ResourceTaskStatus.Paused, target));

        Assert.Equal(new PausedTask(operation, target, ResourceStage.Downloading, 960, 1000), _store.Take());
    }

    [Theory]
    [InlineData(ResourceOperation.Predownload, ResourceTaskStatus.Running)]
    [InlineData(ResourceOperation.Predownload, ResourceTaskStatus.Failed)]
    [InlineData(ResourceOperation.Repair, ResourceTaskStatus.Completed)]
    public void 没有暂停的任务_清除记录(ResourceOperation operation, ResourceTaskStatus status)
    {
        _store.Save(Progress(ResourceOperation.Update, ResourceTaskStatus.Paused));

        _store.Save(Progress(operation, status));

        Assert.Null(_store.Take());
    }

    [Fact]
    public void 没有目标版本_不记()
    {
        _store.Save(Progress(ResourceOperation.Update, ResourceTaskStatus.Paused, target: null));

        Assert.Null(_store.Take());
    }

    [Fact]
    public void 记录损坏_当作没有()
    {
        _settings.Set(SettingKeys.ResourcePaused, "{\"operation\":\"Predownload\"");

        Assert.Null(_store.Take());
    }

    [Fact]
    public void 预下载_临时目录还在且没下载完_可以恢复()
    {
        var task = new PausedTask(ResourceOperation.Predownload, "4.0.0", ResourceStage.Downloading, 960, 1000);
        Assert.False(task.IsCurrent(Info(), _staged));

        Directory.CreateDirectory(DownloadDirectory.ForVersion(_game, "4.0.0"));
        Assert.True(task.IsCurrent(Info(), _staged));

        UpdateJournal.Load(DownloadDirectory.ForVersion(_game, "4.0.0"), "3.8.0").MarkDone("predownload/common");
        Assert.False(task.IsCurrent(Info(), _staged));
    }

    [Fact]
    public void 本地已是目标版本或没有游戏_不恢复()
    {
        var task = new PausedTask(ResourceOperation.Update, "4.0.0", ResourceStage.Downloading, 1, 2);

        Assert.True(task.IsCurrent(Info(), _staged));
        Assert.False(task.IsCurrent(Info("4.0.0"), _staged));
        Assert.False(task.IsCurrent(null, _staged));
    }

    [Fact]
    public void 校验修复_有已下载的文件且版本没变_可以恢复()
    {
        var task = new PausedTask(ResourceOperation.Repair, "3.8.0", ResourceStage.Downloading, 1, 2);
        Assert.False(task.IsCurrent(Info(), _staged));

        Write(DownloadDirectory.ForVersion(_game, "3.8.0"));
        Assert.True(task.IsCurrent(Info(), _staged));
        Assert.False(task.IsCurrent(Info("4.0.0"), _staged));
    }

    [Fact]
    public void 安装_还没有游戏也可以恢复()
    {
        var target = Path.Combine(_game, "New");
        var task = new PausedTask(ResourceOperation.Install, null, ResourceStage.Downloading, 1, 2);
        Write(DownloadDirectory.ForVersion(target, "3.8.0"));
        Assert.False(task.IsCurrent(null, _staged));

        _requests.Set(new GameInstallRequest(target, ["UHD"]));
        Assert.True(task.IsCurrent(null, _staged));
    }
}
