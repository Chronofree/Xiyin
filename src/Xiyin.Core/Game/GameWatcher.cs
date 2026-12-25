using Xiyin.Core.Logging;

namespace Xiyin.Core.Game;

public interface IGameWatcher
{
    GameRunState State { get; }

    GameSession? Current { get; }

    // 在后台线程触发
    event EventHandler<GameEvent>? Changed;

    void Start();

    bool BeginLaunch();

    void CancelLaunch();

    void RefreshNow();
}

// 每 2 秒查一次游戏进程，状态变化时发事件
public sealed class GameWatcher(IGameProcessMonitor monitor, TimeProvider time) : IGameWatcher, IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private readonly GameSessionTracker _tracker = new();
    private readonly Lock _lock = new();
    private CancellationTokenSource? _cts;

    public event EventHandler<GameEvent>? Changed;

    public GameRunState State
    {
        get
        {
            lock (_lock)
            {
                return _tracker.State;
            }
        }
    }

    public GameSession? Current
    {
        get
        {
            lock (_lock)
            {
                return _tracker.Current;
            }
        }
    }

    public void Start()
    {
        if (_cts is not null)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _ = Task.Run(() => RunAsync(token));
    }

    public bool BeginLaunch()
    {
        RefreshNow();

        bool began;
        DateTimeOffset now;
        lock (_lock)
        {
            now = time.GetUtcNow();
            began = _tracker.BeginLaunch(now);
        }

        if (began)
        {
            Changed?.Invoke(this, new GameEvent(GameEventKind.LaunchBegan, null, now));
        }

        return began;
    }

    public void CancelLaunch()
    {
        lock (_lock)
        {
            _tracker.CancelLaunch();
        }
    }

    public void RefreshNow()
    {
        IReadOnlyList<GameEvent> events;
        lock (_lock)
        {
            events = _tracker.Update(monitor.GetProcessIds(), time.GetUtcNow(), monitor.GetStartTime);
        }

        foreach (var change in events)
        {
            LogChange(change);
            Changed?.Invoke(this, change);
        }
    }

    private static void LogChange(GameEvent change)
    {
        switch (change)
        {
            case { Kind: GameEventKind.Started }:
                Log.Info("游戏", "检测到游戏进程");
                break;

            case { Kind: GameEventKind.Restarted, Session: { } before }:
                Log.Info("游戏", $"游戏自动重启，间隔约 {(change.Time - before.LastSeenAt).TotalSeconds:0} 秒，接着算同一局");
                break;

            case { Kind: GameEventKind.Stopped, Session: { } stopped }:
                Log.Info("游戏", $"游戏已退出，本局 {stopped.Duration.TotalMinutes:0} 分钟");
                break;
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    private async Task RunAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(Interval, time);
        var failing = false;
        try
        {
            do
            {
                try
                {
                    RefreshNow();
                    failing = false;
                }
                catch (Exception e)
                {
                    // 连续失败只记第一次
                    if (!failing)
                    {
                        Log.Warning("游戏", "检测游戏进程失败", e);
                    }

                    failing = true;
                }
            }
            while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException)
        {
            // 程序退出时取消
        }
    }
}