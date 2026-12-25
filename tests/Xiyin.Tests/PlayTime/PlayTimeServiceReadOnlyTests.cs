using Xiyin.Core.Game;
using Xiyin.Core.PlayTime;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.PlayTime;

public sealed class PlayTimeServiceReadOnlyTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 16, 12, 0, 0, TimeSpan.FromHours(8));

    private readonly FakeGameProcessMonitor _monitor = new();
    private readonly ManualTimeProvider _clock = new(T0)
    {
        Zone = TimeZoneInfo.CreateCustomTimeZone("Xiyin+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8"),
    };
    private readonly InMemoryPlayTimeStore _store = new();
    private readonly GameWatcher _watcher;
    private readonly PlayTimeService _service;

    public PlayTimeServiceReadOnlyTests()
    {
        _watcher = new GameWatcher(_monitor, _clock);
        _service = new PlayTimeService(_store, _watcher, _clock, PlayTimeMode.ReadOnly);
    }

    public void Dispose() => _service.Dispose();

    private void GameAppears(int processId, DateTimeOffset createdAt)
    {
        _monitor.ProcessIds.Add(processId);
        _monitor.StartTimes[processId] = createdAt;
        _watcher.RefreshNow();
    }

    private void GameStops(DateTimeOffset lastSeen)
    {
        _clock.Now = lastSeen;
        _watcher.RefreshNow();
        _monitor.ProcessIds.Clear();
        _clock.Now = lastSeen.AddSeconds(10);
        _watcher.RefreshNow();
    }

    [Fact]
    public void 游戏开始_不写数据库_但发出Changed()
    {
        var count = 0;
        _service.Changed += (_, _) => count++;
        _service.Start();

        GameAppears(100, T0);

        Assert.Empty(_store.Sessions);
        Assert.Equal(1, count);
    }

    [Fact]
    public void 保存当前游玩_只读模式不写入()
    {
        _service.Start();
        GameAppears(100, T0);
        _clock.Now = T0.AddMinutes(5);

        _service.SaveCurrent();

        Assert.Empty(_store.Sessions);
    }

    [Fact]
    public void 游戏运行中_快照算到当前时间()
    {
        _service.Start();
        GameAppears(100, T0);
        _clock.Now = T0.AddMinutes(30);

        var snapshot = _service.GetSnapshot();

        Assert.True(snapshot.IsPlaying);
        Assert.Equal(T0.AddMinutes(30), Assert.Single(snapshot.Sessions).EndedAt);
    }

    [Fact]
    public void 刚结束_数据库的结束时间较早_快照用本进程看到的结束时间()
    {
        _store.Save(new PlaySession(100, T0, T0.AddMinutes(5), false, false, false));
        _service.Start();
        GameAppears(100, T0);

        GameStops(T0.AddMinutes(10));

        var session = Assert.Single(_service.GetSnapshot().Sessions);
        Assert.Equal(T0.AddMinutes(10), session.EndedAt);
        Assert.True(session.Finished);
    }

    [Fact]
    public void 刚结束_数据库的结束时间更晚_以数据库为准()
    {
        _store.Save(new PlaySession(100, T0, T0.AddMinutes(20), false, false, true));
        _service.Start();
        GameAppears(100, T0);

        GameStops(T0.AddMinutes(10));

        Assert.Equal(T0.AddMinutes(20), Assert.Single(_service.GetSnapshot().Sessions).EndedAt);
    }

    [Fact]
    public void 刚结束_数据库里没有这一局_快照里也有()
    {
        _service.Start();
        GameAppears(100, T0);

        GameStops(T0.AddMinutes(10));

        var snapshot = _service.GetSnapshot();
        Assert.False(snapshot.IsPlaying);
        Assert.Equal(TimeSpan.FromMinutes(10), Assert.Single(snapshot.Sessions).Duration);
    }

    [Fact]
    public void 游戏重启后才打开窗口_不重复计时()
    {
        // 后台上次保存是在重启前
        _store.Save(new PlaySession(100, T0, T0.AddMinutes(20), true, false, false));
        _service.Start();
        _clock.Now = T0.AddMinutes(21);
        GameAppears(200, T0.AddMinutes(20).AddSeconds(30));

        var playing = _service.GetSnapshot();
        Assert.Equal(TimeSpan.FromMinutes(21), Assert.Single(playing.Sessions).Duration);
        Assert.Equal(T0, playing.Live!.StartedAt);

        GameStops(T0.AddMinutes(40));

        var stopped = Assert.Single(_service.GetSnapshot().Sessions);
        Assert.Equal(TimeSpan.FromMinutes(40), stopped.Duration);
        Assert.True(stopped.Finished);
    }
}
