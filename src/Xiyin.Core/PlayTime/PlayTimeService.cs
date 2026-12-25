using Xiyin.Core.Game;
using Xiyin.Core.Logging;

namespace Xiyin.Core.PlayTime;

public interface IPlayTimeService
{
    event EventHandler? Changed;

    void Start();

    void SaveCurrent();

    PlayTimeSummary GetSummary();

    PlayTimeSnapshot GetSnapshot();
}

public enum PlayTimeMode
{
    Record,
    ReadOnly,
}

public sealed class PlayTimeService(
    IPlayTimeStore store,
    IGameWatcher watcher,
    TimeProvider time,
    PlayTimeMode mode = PlayTimeMode.Record)
    : IPlayTimeService, IDisposable
{
    public static readonly TimeSpan SaveInterval = TimeSpan.FromMinutes(1);

    private readonly Lock _lock = new();
    private CancellationTokenSource? _cts;

    private PlaySession? _lastStopped;

    public event EventHandler? Changed;

    public PlayTimeMode Mode => mode;

    public void Start()
    {
        if (_cts is not null)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        watcher.Changed += OnGameChanged;
        SaveCurrent();

        var token = _cts.Token;
        _ = Task.Run(() => RunAsync(token));
    }

    public void SaveCurrent()
    {
        if (mode == PlayTimeMode.Record && watcher.Current is { } session)
        {
            Save(session, finished: false);
        }
    }

    public PlayTimeSummary GetSummary() => GetSnapshot().Summarize();

    public PlayTimeSnapshot GetSnapshot()
    {
        var now = time.GetUtcNow();
        var sessions = store.GetAll().ToList();
        PlaySession? live = null;

        if (_lastStopped is { } stopped)
        {
            MergeSeen(sessions, stopped);
        }

        if (watcher.Current is { } current)
        {
            var record = PlaySessionMatcher.Identify(sessions, ToRecord(current, finished: false) with { EndedAt = now });
            sessions.RemoveAll(s => s.ProcessId == record.ProcessId && s.StartedAt == record.StartedAt);
            sessions.Add(record);
            live = record;
        }

        return new PlayTimeSnapshot(sessions, live, now, time.LocalTimeZone);
    }

    public void Dispose()
    {
        watcher.Changed -= OnGameChanged;
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    public static PlaySession ToRecord(GameSession session, bool finished) => new(
        session.ProcessId,
        ToSeconds(session.StartedAt),
        ToSeconds(session.LastSeenAt),
        session.LaunchedByXiyin,
        session.FoundAtStartup,
        finished);

    private static DateTimeOffset ToSeconds(DateTimeOffset value) =>
        DateTimeOffset.FromUnixTimeSeconds(value.ToUnixTimeSeconds());

    private static void MergeSeen(List<PlaySession> sessions, PlaySession seen)
    {
        var index = PlaySessionMatcher.IndexOf(sessions, seen);
        if (index < 0)
        {
            sessions.Add(seen);
            return;
        }

        var stored = sessions[index];
        if (seen.EndedAt > stored.EndedAt)
        {
            sessions[index] = stored with { EndedAt = seen.EndedAt, Finished = true };
        }
    }

    private void OnGameChanged(object? sender, GameEvent e)
    {
        if (e.Session is null)
        {
            return;
        }

        if (e.Kind == GameEventKind.Started)
        {
            Record(e.Session, finished: false);
        }
        else if (e.Kind == GameEventKind.Stopped)
        {
            _lastStopped = ToRecord(e.Session, finished: true);
            Record(e.Session, finished: true);
        }
    }

    private void Record(GameSession session, bool finished)
    {
        if (mode == PlayTimeMode.Record)
        {
            Save(session, finished);
        }
        else
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Save(GameSession session, bool finished)
    {
        try
        {
            lock (_lock)
            {
                store.Save(PlaySessionMatcher.Identify([.. store.GetAll()], ToRecord(session, finished)));
            }
        }
        catch (Exception e)
        {
            Log.Warning("时长", "保存失败", e);
            return;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task RunAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(SaveInterval, time);
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                if (mode == PlayTimeMode.Record)
                {
                    SaveCurrent();
                }
                else if (watcher.Current is not null)
                {
                    Changed?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 程序退出时取消
        }
    }
}