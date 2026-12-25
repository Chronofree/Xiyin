namespace Xiyin.Core.Game;

public enum GameRunState
{
    NotRunning,
    Launching,
    Running,
}

public enum GameEventKind
{
    LaunchBegan,
    Started,

    // 游戏自己重启，仍是同一局；Session 是重启前最后的状态
    Restarted,
    Stopped,
    LaunchTimedOut,
}

// ProcessId：这一局最初的进程，游戏自动重启后不变
public sealed record GameSession(
    int ProcessId,
    DateTimeOffset StartedAt,
    DateTimeOffset LastSeenAt,
    bool FoundAtStartup,
    bool LaunchedByXiyin)
{
    public TimeSpan Duration => LastSeenAt - StartedAt;
}

public sealed record GameEvent(GameEventKind Kind, GameSession? Session, DateTimeOffset Time);

public sealed class GameSessionTracker
{
    public static readonly TimeSpan LaunchTimeout = TimeSpan.FromSeconds(60);

    // 进程消失后等这么久才算结束：游戏内更新完会自动重启，进程 ID 会变
    public static readonly TimeSpan RestartWait = TimeSpan.FromSeconds(10);

    private DateTimeOffset? _launchDeadline;
    private bool _checked;

    // 正在跟踪的进程，重启后换成新的
    private int _processId;

    public GameSession? Current { get; private set; }

    public GameRunState State =>
        Current is not null ? GameRunState.Running
        : _launchDeadline is not null ? GameRunState.Launching
        : GameRunState.NotRunning;

    // 游戏已在运行时返回 false
    public bool BeginLaunch(DateTimeOffset now)
    {
        if (Current is not null)
        {
            return false;
        }

        _launchDeadline = now + LaunchTimeout;
        return true;
    }

    public bool CancelLaunch()
    {
        if (_launchDeadline is null)
        {
            return false;
        }

        _launchDeadline = null;
        return true;
    }

    public IReadOnlyList<GameEvent> Update(
        IReadOnlyCollection<int> processIds,
        DateTimeOffset now,
        Func<int, DateTimeOffset?> getStartTime)
    {
        var events = new List<GameEvent>();
        var firstCheck = !_checked;
        _checked = true;

        if (Current is { } session)
        {
            if (processIds.Contains(_processId))
            {
                Current = session with { LastSeenAt = now };
                return events;
            }

            if (now - session.LastSeenAt < RestartWait)
            {
                if (processIds.Count > 0)
                {
                    _processId = processIds.Min();
                    Current = session with { LastSeenAt = now };
                    events.Add(new GameEvent(GameEventKind.Restarted, session, now));
                }

                return events;
            }

            Current = null;
            events.Add(new GameEvent(GameEventKind.Stopped, session, now));
        }

        if (processIds.Count > 0)
        {
            _processId = processIds.Min();
            var startedAt = getStartTime(_processId) is { } created && created <= now ? created : now;
            Current = new GameSession(_processId, startedAt, now, firstCheck, _launchDeadline is not null);
            _launchDeadline = null;
            events.Add(new GameEvent(GameEventKind.Started, Current, now));
        }
        else if (_launchDeadline is { } deadline && now >= deadline)
        {
            _launchDeadline = null;
            events.Add(new GameEvent(GameEventKind.LaunchTimedOut, null, now));
        }

        return events;
    }
}