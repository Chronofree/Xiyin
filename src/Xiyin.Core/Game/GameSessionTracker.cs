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
    Stopped,
    LaunchTimedOut,
}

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

    private DateTimeOffset? _launchDeadline;
    private bool _checked;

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
            if (processIds.Contains(session.ProcessId))
            {
                Current = session with { LastSeenAt = now };
                return events;
            }

            Current = null;
            events.Add(new GameEvent(GameEventKind.Stopped, session, now));
        }

        if (processIds.Count > 0)
        {
            var processId = processIds.Min();
            var startedAt = getStartTime(processId) is { } created && created <= now ? created : now;
            Current = new GameSession(processId, startedAt, now, firstCheck, _launchDeadline is not null);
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