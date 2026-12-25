using Xiyin.Core.Game;
using Xiyin.Core.PlayTime;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.PlayTime;

public sealed class PlayTimeServiceTests : IDisposable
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

    public PlayTimeServiceTests()
    {
        _watcher = new GameWatcher(_monitor, _clock);
        _service = new PlayTimeService(_store, _watcher, _clock);
    }

    public void Dispose() => _service.Dispose();

    private void GameAppears(int processId, DateTimeOffset createdAt)
    {
        _monitor.ProcessIds.Add(processId);
        _monitor.StartTimes[processId] = createdAt;
        _watcher.RefreshNow();
    }

    [Fact]
    public void 游戏开始_立即写入一条未结束的记录()
    {
        _service.Start();

        GameAppears(100, T0);

        var saved = Assert.Single(_store.Sessions);
        Assert.Equal(T0, saved.StartedAt);
        Assert.False(saved.Finished);
    }

    [Fact]
    public void 游戏结束_结束时间为最后一次看到进程的时间()
    {
        _service.Start();
        GameAppears(100, T0);
        _clock.Now = T0.AddMinutes(10);
        _watcher.RefreshNow();

        _monitor.ProcessIds.Clear();
        _clock.Now = T0.AddMinutes(10).AddSeconds(10);
        _watcher.RefreshNow();

        var saved = Assert.Single(_store.Sessions);
        Assert.True(saved.Finished);
        Assert.Equal(T0.AddMinutes(10), saved.EndedAt);
    }

    [Fact]
    public void 服务启动前游戏已在运行_启动时立即保存()
    {
        GameAppears(100, T0.AddMinutes(-30));

        _service.Start();

        Assert.Equal(T0.AddMinutes(-30), Assert.Single(_store.Sessions).StartedAt);
    }

    [Fact]
    public void 定期保存_更新结束时间()
    {
        _service.Start();
        GameAppears(100, T0);
        _clock.Now = T0.AddMinutes(5);
        _watcher.RefreshNow();

        _service.SaveCurrent();

        Assert.Equal(T0.AddMinutes(5), Assert.Single(_store.Sessions).EndedAt);
    }

    [Fact]
    public void 游戏运行中_汇总算到当前时间()
    {
        _service.Start();
        GameAppears(100, T0);
        _clock.Now = T0.AddMinutes(30);

        var summary = _service.GetSummary();

        Assert.Equal(TimeSpan.FromMinutes(30), summary.Today);
        Assert.True(summary.IsPlaying);
        Assert.Single(_store.Sessions);
    }

    [Fact]
    public void 快照里正在进行的游玩算到当前时间()
    {
        _service.Start();
        GameAppears(100, T0);
        _clock.Now = T0.AddMinutes(30);

        var snapshot = _service.GetSnapshot();

        Assert.True(snapshot.IsPlaying);
        Assert.Equal(T0.AddMinutes(30), snapshot.Live!.EndedAt);
        Assert.Single(snapshot.Sessions);
    }

    [Fact]
    public void 写入记录后发出Changed()
    {
        var count = 0;
        _service.Changed += (_, _) => count++;
        _service.Start();

        GameAppears(100, T0);

        Assert.Equal(1, count);
    }

    [Fact]
    public void 游戏自动重启_只有一条记录()
    {
        _service.Start();
        GameAppears(100, T0);
        _clock.Now = T0.AddMinutes(20);
        _watcher.RefreshNow();

        _monitor.ProcessIds.Clear();
        _clock.Now = T0.AddMinutes(20).AddSeconds(4);
        GameAppears(200, _clock.Now);
        _clock.Now = T0.AddMinutes(50);
        _watcher.RefreshNow();
        _service.SaveCurrent();

        var saved = Assert.Single(_store.Sessions);
        Assert.Equal((100, T0, T0.AddMinutes(50)), (saved.ProcessId, saved.StartedAt, saved.EndedAt));
    }

    [Fact]
    public void 游戏重启后汐音也重新打开_接着原来的记录()
    {
        _store.Save(new PlaySession(100, T0, T0.AddMinutes(30), true, false, false));
        _clock.Now = T0.AddMinutes(31);
        _service.Start();

        GameAppears(200, T0.AddMinutes(20));

        var saved = Assert.Single(_store.Sessions);
        Assert.Equal((T0, T0.AddMinutes(31)), (saved.StartedAt, saved.EndedAt));
    }

    [Fact]
    public void 上一局已结束_再开的游戏是新的一局()
    {
        _store.Save(new PlaySession(100, T0, T0.AddMinutes(10), true, false, true));
        _clock.Now = T0.AddMinutes(11);
        _service.Start();

        GameAppears(200, T0.AddMinutes(11));

        Assert.Equal(2, _store.Sessions.Count);
    }
}
