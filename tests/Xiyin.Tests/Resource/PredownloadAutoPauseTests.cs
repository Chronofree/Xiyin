using Xiyin.Core.Game;
using Xiyin.Core.Resource;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class PredownloadAutoPauseTests : IDisposable
{
    private readonly FakeGameWatcher _watcher = new();
    private readonly ResourceTaskRunner _runner = new(TimeProvider.System);
    private readonly InMemorySettingStore _store = new();
    private readonly ResourceSettings _settings;
    private readonly PredownloadAutoPause _auto;

    public PredownloadAutoPauseTests()
    {
        _settings = new ResourceSettings(_store);
        _auto = new PredownloadAutoPause(_watcher, _runner, _settings, new PausedTaskStore(_store));
    }

    public void Dispose()
    {
        _auto.Dispose();
        _runner.Cancel();
    }

    private ResourceTaskStatus? Status => _runner.Current?.Status;

    private bool HasRecord => !string.IsNullOrEmpty(_store.Get(SettingKeys.ResourcePaused));

    // 一直执行到被暂停或取消
    private static ResourceJob Job(ResourceOperation operation = ResourceOperation.Predownload) =>
        new(operation, "4.0.0", (_, token) => Task.Delay(Timeout.Infinite, token));

    private void GameStarts() => _watcher.Raise(GameEventKind.Started, GameRunState.Running);

    private void GameStops() => _watcher.Raise(GameEventKind.Stopped, GameRunState.NotRunning);

    private async Task PausedByGameAsync()
    {
        await _auto.StartAsync();
        _runner.Start(Job());
        GameStarts();
        await _runner.WaitAsync();
        Assert.True(_runner.Current!.PausedByGame);
    }

    private void Restore(bool pausedByGame) =>
        _runner.Restore(Job(), ResourceStage.Downloading, 960, 1000, pausedByGame);

    [Fact]
    public async Task 游戏启动时暂停_退出后继续()
    {
        await PausedByGameAsync();

        GameStops();

        Assert.Equal(ResourceTaskStatus.Running, Status);
    }

    [Fact]
    public async Task 用户自己暂停的_退出游戏后仍暂停()
    {
        await _auto.StartAsync();
        _runner.Start(Job());
        _runner.Pause();
        await _runner.WaitAsync();

        GameStarts();
        GameStops();

        Assert.Equal(ResourceTaskStatus.Paused, Status);
    }

    [Fact]
    public async Task 游戏自动重启_不恢复下载()
    {
        await PausedByGameAsync();

        _watcher.Raise(GameEventKind.Restarted, GameRunState.Running);

        Assert.Equal(ResourceTaskStatus.Paused, Status);
    }

    [Fact]
    public async Task 退出后马上又有新的一局_不恢复下载()
    {
        await PausedByGameAsync();

        // 同一次检查里先后发出退出和启动
        _watcher.Raise(GameEventKind.Stopped, GameRunState.Running);
        _watcher.Raise(GameEventKind.Started, GameRunState.Running);
        Assert.Equal(ResourceTaskStatus.Paused, Status);

        GameStops();
        Assert.Equal(ResourceTaskStatus.Running, Status);
    }

    [Fact]
    public async Task 游戏运行时手动继续_本局不再暂停_下一局仍暂停()
    {
        await PausedByGameAsync();

        _runner.Resume();
        _watcher.Raise(GameEventKind.Restarted, GameRunState.Running);
        Assert.Equal(ResourceTaskStatus.Running, Status);

        GameStops();
        Assert.Equal(ResourceTaskStatus.Running, Status);

        GameStarts();
        await _runner.WaitAsync();
        Assert.True(_runner.Current!.PausedByGame);
    }

    [Fact]
    public async Task 游戏运行时开始预下载_不暂停()
    {
        await _auto.StartAsync();
        GameStarts();

        _runner.Start(Job());

        Assert.Equal(ResourceTaskStatus.Running, Status);
    }

    [Fact]
    public async Task 游戏运行时继续后又自己暂停_退出后不继续()
    {
        await PausedByGameAsync();
        _runner.Resume();
        _runner.Pause();
        await _runner.WaitAsync();

        GameStops();

        Assert.Equal(ResourceTaskStatus.Paused, Status);
    }

    [Fact]
    public async Task 关闭开关_不暂停()
    {
        _settings.PausePredownloadInGame = false;
        await _auto.StartAsync();
        _runner.Start(Job());

        GameStarts();

        Assert.Equal(ResourceTaskStatus.Running, Status);
    }

    [Fact]
    public async Task 自动暂停后关闭开关_退出游戏后仍继续()
    {
        await PausedByGameAsync();
        _settings.PausePredownloadInGame = false;

        GameStops();

        Assert.Equal(ResourceTaskStatus.Running, Status);
    }

    [Theory]
    [InlineData(ResourceOperation.Update)]
    [InlineData(ResourceOperation.Repair)]
    [InlineData(ResourceOperation.Install)]
    public async Task 其他任务_不暂停(ResourceOperation operation)
    {
        await _auto.StartAsync();
        _runner.Start(Job(operation));

        GameStarts();

        Assert.Equal(ResourceTaskStatus.Running, Status);
    }

    [Fact]
    public async Task 任务停下之前游戏已退出_停下后继续()
    {
        var runs = 0;
        var stop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await _auto.StartAsync();
        _runner.Start(new ResourceJob(ResourceOperation.Predownload, "4.0.0", async (_, token) =>
        {
            if (Interlocked.Increment(ref runs) == 1)
            {
                await stop.Task;
                token.ThrowIfCancellationRequested();
            }
        }));
        var first = _runner.WaitAsync();

        GameStarts();
        GameStops();
        stop.SetResult();
        await first;
        await _runner.WaitAsync();

        Assert.Equal(2, runs);
        Assert.Equal(ResourceTaskStatus.Completed, Status);
    }

    [Fact]
    public async Task 启动时恢复因游戏暂停的_游戏没在运行就继续()
    {
        Restore(pausedByGame: true);

        await _auto.StartAsync();

        Assert.Equal(ResourceTaskStatus.Running, Status);
    }

    [Fact]
    public async Task 启动时恢复用户暂停的_不继续()
    {
        Restore(pausedByGame: false);

        await _auto.StartAsync();

        Assert.Equal(ResourceTaskStatus.Paused, Status);
    }

    [Fact]
    public async Task 启动时才查到游戏在运行_退出后再继续()
    {
        Restore(pausedByGame: true);
        _watcher.OnRefresh = GameStarts;

        await _auto.StartAsync();
        Assert.Equal(ResourceTaskStatus.Paused, Status);
        Assert.True(HasRecord);

        GameStops();
        Assert.Equal(ResourceTaskStatus.Running, Status);
    }

    [Fact]
    public async Task 启动时查进程出错_不继续也不抛出()
    {
        Restore(pausedByGame: true);
        _watcher.OnRefresh = () => throw new InvalidOperationException();

        await _auto.StartAsync();

        Assert.Equal(ResourceTaskStatus.Paused, Status);
    }

    [Fact]
    public async Task 自动暂停时立即保存_继续后清除()
    {
        await PausedByGameAsync();
        Assert.True(HasRecord);

        _runner.Resume();

        Assert.False(HasRecord);
    }

    [Fact]
    public async Task 自动暂停后取消_清除记录()
    {
        await PausedByGameAsync();

        _runner.Cancel();
        GameStops();

        Assert.Null(_runner.Current);
        Assert.False(HasRecord);
    }

    [Fact]
    public async Task 停用后_不再处理()
    {
        await PausedByGameAsync();

        _auto.Dispose();
        GameStops();

        Assert.Equal(ResourceTaskStatus.Paused, Status);
        Assert.True(HasRecord);
    }
}
