using Xiyin.Core.Game;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Game;

public sealed class GameWatcherTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeGameProcessMonitor _monitor = new();
    private readonly ManualTimeProvider _clock = new(T0);
    private readonly List<GameEvent> _events = [];
    private readonly GameWatcher _watcher;

    public GameWatcherTests()
    {
        _watcher = new GameWatcher(_monitor, _clock);
        _watcher.Changed += (_, change) => _events.Add(change);
    }

    [Fact]
    public void 检测到进程_发开始事件_时间取自时钟()
    {
        _monitor.ProcessIds.Add(100);

        _watcher.RefreshNow();

        var change = Assert.Single(_events);
        Assert.Equal(GameEventKind.Started, change.Kind);
        Assert.Equal(T0, change.Time);
        Assert.Equal(GameRunState.Running, _watcher.State);
    }

    [Fact]
    public void 开始启动时游戏已在运行_返回false_不算汐音启动()
    {
        _watcher.RefreshNow();
        _clock.Now = T0.AddSeconds(1);
        _monitor.ProcessIds.Add(100);

        Assert.False(_watcher.BeginLaunch());

        Assert.Equal(GameEventKind.Started, Assert.Single(_events).Kind);
        Assert.False(_watcher.Current!.LaunchedByXiyin);
    }

    [Fact]
    public void 开始启动后进程马上出现_算汐音启动()
    {
        _watcher.RefreshNow();
        Assert.True(_watcher.BeginLaunch());

        _monitor.ProcessIds.Add(100);
        _clock.Now = T0.AddSeconds(1);
        _watcher.RefreshNow();

        Assert.Equal(new[] { GameEventKind.LaunchBegan, GameEventKind.Started }, _events.Select(e => e.Kind));
        Assert.True(_watcher.Current!.LaunchedByXiyin);
    }

    [Fact]
    public void 取消启动_回到未运行()
    {
        _watcher.RefreshNow();
        _watcher.BeginLaunch();

        _watcher.CancelLaunch();

        Assert.Equal(GameRunState.NotRunning, _watcher.State);
    }

    [Fact]
    public void 开始启动时进程还没出现_状态为正在启动()
    {
        _watcher.RefreshNow();

        _watcher.BeginLaunch();

        Assert.Equal(GameEventKind.LaunchBegan, Assert.Single(_events).Kind);
        Assert.Equal(GameRunState.Launching, _watcher.State);
    }

    [Fact]
    public void 进程退出_发结束事件()
    {
        _monitor.ProcessIds.Add(100);
        _watcher.RefreshNow();

        _monitor.ProcessIds.Clear();
        _clock.Now = T0.AddSeconds(10);
        _watcher.RefreshNow();

        Assert.Equal(GameEventKind.Stopped, _events[^1].Kind);
        Assert.Equal(GameRunState.NotRunning, _watcher.State);
    }
}