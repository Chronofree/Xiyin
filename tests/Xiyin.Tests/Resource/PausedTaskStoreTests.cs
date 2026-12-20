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

    public PausedTaskStoreTests()
    {
        Directory.CreateDirectory(_game);
        _store = new PausedTaskStore(_settings);
    }

    public void Dispose() => Directory.Delete(_game, recursive: true);

    private static ResourceProgress Progress(
        ResourceOperation operation, ResourceTaskStatus status, string? target = "4.0.0") =>
        new(operation, target, status, ResourceStage.Downloading, new TransferSnapshot(960, 1000, null, null));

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

    [Theory]
    [InlineData(ResourceOperation.Predownload, ResourceTaskStatus.Running)]
    [InlineData(ResourceOperation.Predownload, ResourceTaskStatus.Failed)]
    [InlineData(ResourceOperation.Repair, ResourceTaskStatus.Paused)]
    [InlineData(ResourceOperation.Install, ResourceTaskStatus.Paused)]
    public void 不是暂停的预下载或更新_清除记录(ResourceOperation operation, ResourceTaskStatus status)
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
        Assert.False(task.IsCurrent(Info()));

        Directory.CreateDirectory(DownloadDirectory.ForVersion(_game, "4.0.0"));
        Assert.True(task.IsCurrent(Info()));

        UpdateJournal.Load(DownloadDirectory.ForVersion(_game, "4.0.0"), "3.8.0").MarkDone("predownload/common");
        Assert.False(task.IsCurrent(Info()));
    }

    [Fact]
    public void 本地已是目标版本或没有游戏_不恢复()
    {
        var task = new PausedTask(ResourceOperation.Update, "4.0.0", ResourceStage.Downloading, 1, 2);

        Assert.True(task.IsCurrent(Info()));
        Assert.False(task.IsCurrent(Info("4.0.0")));
        Assert.False(task.IsCurrent(null));
    }
}
