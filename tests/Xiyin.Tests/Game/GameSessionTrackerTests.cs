using Xiyin.Core.Game;

namespace Xiyin.Tests.Game;

public sealed class GameSessionTrackerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);

    private readonly GameSessionTracker _tracker = new();
    private readonly Dictionary<int, DateTimeOffset> _startTimes = [];

    private IReadOnlyList<GameEvent> Update(DateTimeOffset now, params int[] ids) =>
        _tracker.Update(ids, now, id => _startTimes.TryGetValue(id, out var time) ? time : null);

    [Fact]
    public void 没有游戏进程_保持未运行_没有事件()
    {
        Assert.Empty(Update(T0));
        Assert.Equal(GameRunState.NotRunning, _tracker.State);
        Assert.Null(_tracker.Current);
    }

    [Fact]
    public void 第一次检测时游戏已在运行_发开始事件_开始时间取进程创建时间()
    {
        _startTimes[100] = T0.AddMinutes(-30);

        var change = Assert.Single(Update(T0, 100));

        Assert.Equal(GameEventKind.Started, change.Kind);
        Assert.Equal(100, change.Session!.ProcessId);
        Assert.Equal(T0.AddMinutes(-30), change.Session.StartedAt);
        Assert.True(change.Session.FoundAtStartup);
        Assert.False(change.Session.LaunchedByXiyin);
        Assert.Equal(GameRunState.Running, _tracker.State);
    }

    [Fact]
    public void 之后才出现的进程_不算已在运行()
    {
        Update(T0);

        var change = Assert.Single(Update(T0.AddSeconds(2), 100));

        Assert.False(change.Session!.FoundAtStartup);
    }

    [Fact]
    public void 取不到创建时间_用检测到的时间()
    {
        var change = Assert.Single(Update(T0, 100));

        Assert.Equal(T0, change.Session!.StartedAt);
    }

    [Fact]
    public void 创建时间晚于检测时间_用检测到的时间()
    {
        _startTimes[100] = T0.AddSeconds(5);

        var change = Assert.Single(Update(T0, 100));

        Assert.Equal(T0, change.Session!.StartedAt);
    }

    [Fact]
    public void 同一进程持续运行_没有新事件_更新最后看到的时间()
    {
        Update(T0, 100);

        Assert.Empty(Update(T0.AddSeconds(2), 100));
        Assert.Equal(T0.AddSeconds(2), _tracker.Current!.LastSeenAt);
    }

    [Fact]
    public void 进程消失_发结束事件_结束时间取最后看到的时间()
    {
        _startTimes[100] = T0;
        Update(T0, 100);
        Update(T0.AddMinutes(10), 100);

        var change = Assert.Single(Update(T0.AddMinutes(10).AddSeconds(10)));

        Assert.Equal(GameEventKind.Stopped, change.Kind);
        Assert.Equal(T0.AddMinutes(10), change.Session!.LastSeenAt);
        Assert.Equal(TimeSpan.FromMinutes(10), change.Session.Duration);
        Assert.Equal(T0.AddMinutes(10).AddSeconds(10), change.Time);
        Assert.Equal(GameRunState.NotRunning, _tracker.State);
    }

    [Fact]
    public void 启动后进程出现_从正在启动变为运行中_标明由汐音启动()
    {
        Update(T0);
        Assert.True(_tracker.BeginLaunch(T0));
        Assert.Equal(GameRunState.Launching, _tracker.State);

        var change = Assert.Single(Update(T0.AddSeconds(5), 100));

        Assert.Equal(GameEventKind.Started, change.Kind);
        Assert.True(change.Session!.LaunchedByXiyin);
        Assert.Equal(GameRunState.Running, _tracker.State);
    }

    [Fact]
    public void 启动后60秒没有进程_发启动超时_回到未运行()
    {
        Update(T0);
        _tracker.BeginLaunch(T0);

        Assert.Empty(Update(T0.AddSeconds(59)));
        Assert.Equal(GameRunState.Launching, _tracker.State);

        var change = Assert.Single(Update(T0.AddSeconds(60)));
        Assert.Equal(GameEventKind.LaunchTimedOut, change.Kind);
        Assert.Equal(GameRunState.NotRunning, _tracker.State);
    }

    [Fact]
    public void 游戏运行中再次开始启动_忽略()
    {
        Update(T0, 100);

        Assert.False(_tracker.BeginLaunch(T0));
        Assert.Equal(GameRunState.Running, _tracker.State);
    }

    [Fact]
    public void 进程刚消失_先等一会儿_仍算运行中()
    {
        Update(T0, 100);

        Assert.Empty(Update(T0.AddSeconds(2)));
        Assert.Empty(Update(T0.AddSeconds(8)));
        Assert.Equal(GameRunState.Running, _tracker.State);
        Assert.Equal(T0, _tracker.Current!.LastSeenAt);
    }

    [Fact]
    public void 等待时出现新进程_接着算同一局()
    {
        _startTimes[100] = T0;
        _startTimes[200] = T0.AddSeconds(5);
        Update(T0.AddSeconds(-2));
        _tracker.BeginLaunch(T0);
        Update(T0, 100);
        Update(T0.AddSeconds(2));

        var change = Assert.Single(Update(T0.AddSeconds(6), 200));

        Assert.Equal(GameEventKind.Restarted, change.Kind);
        Assert.Equal(T0, change.Session!.LastSeenAt);
        Assert.Equal(new GameSession(100, T0, T0.AddSeconds(6), false, true), _tracker.Current);
    }

    [Fact]
    public void 重启后的进程退出_只结束一次_时长从最初算起()
    {
        Update(T0, 100);
        Update(T0.AddSeconds(4), 200);
        Assert.Empty(Update(T0.AddMinutes(5), 200));

        var change = Assert.Single(Update(T0.AddMinutes(5).AddSeconds(10)));

        Assert.Equal(GameEventKind.Stopped, change.Kind);
        Assert.Equal(100, change.Session!.ProcessId);
        Assert.Equal(TimeSpan.FromMinutes(5), change.Session.Duration);
    }

    [Fact]
    public void 隔太久才出现新进程_先结束旧的再开始新的()
    {
        Update(T0, 100);

        var changes = Update(T0.AddSeconds(10), 200);

        Assert.Equal(2, changes.Count);
        Assert.Equal((GameEventKind.Stopped, 100), (changes[0].Kind, changes[0].Session!.ProcessId));
        Assert.Equal((GameEventKind.Started, 200), (changes[1].Kind, changes[1].Session!.ProcessId));
        Assert.False(changes[1].Session!.FoundAtStartup);
    }

    [Fact]
    public void 同时有多个游戏进程_跟踪ID最小的()
    {
        var change = Assert.Single(Update(T0, 300, 200));

        Assert.Equal(200, change.Session!.ProcessId);
    }

    [Fact]
    public void 取消启动_回到未运行_之后出现的进程不算汐音启动()
    {
        Update(T0);
        _tracker.BeginLaunch(T0);

        Assert.True(_tracker.CancelLaunch());
        Assert.Equal(GameRunState.NotRunning, _tracker.State);

        var change = Assert.Single(Update(T0.AddSeconds(2), 100));
        Assert.False(change.Session!.LaunchedByXiyin);
    }

    [Fact]
    public void 不在正在启动时取消_返回false()
    {
        Assert.False(_tracker.CancelLaunch());
    }
}