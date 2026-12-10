using Xiyin.Core.Game;

namespace Xiyin.Core.Gacha;

public enum GachaUpdateKind
{
    Updated,

    UpToDate,

    NoRecords,

    NoGameDirectory,

    NeedOpenRecord,

    LoggingDisabled,

    LogUnreadable,

    SyncFailed,

    Failed,
}

public enum GachaLinkSource
{
    Log,

    Saved,

    Manual,
}

public sealed record GachaUpdateOutcome(
    GachaUpdateKind Kind,
    GachaLinkSource? Source = null,
    GachaSyncResult? Sync = null,
    bool SavedLinkExpired = false,
    string? Error = null);

public enum LoggingEnableKind
{
    Enabled,

    AlreadyEnabled,

    GameRunning,

    NoGameDirectory,

    Failed,
}

public sealed record LoggingEnableOutcome(LoggingEnableKind Kind, string? BackupPath = null, string? Error = null);

public interface IGachaUpdater
{
    bool IsRunning { get; }

    int? CompletedPools { get; }

    event EventHandler? StateChanged;

    Task<GachaUpdateOutcome> UpdateAsync();

    Task<GachaUpdateOutcome> UpdateAsync(GachaLink link);

    GachaUpdateOutcome? TakeOutcome();

    LoggingEnableOutcome EnableLogging();
}

public sealed class GachaUpdater(
    IGameLocator locator,
    IGachaLogReader logReader,
    IGachaSyncService sync,
    IGameWatcher watcher) : IGachaUpdater
{
    private readonly Lock _lock = new();
    private TaskCompletionSource<GachaUpdateOutcome>? _running;
    private GachaUpdateOutcome? _outcome;
    private int? _completedPools;

    public event EventHandler? StateChanged;

    public bool IsRunning
    {
        get
        {
            lock (_lock)
            {
                return _running is not null;
            }
        }
    }

    public int? CompletedPools
    {
        get
        {
            lock (_lock)
            {
                return _completedPools;
            }
        }
    }

    public Task<GachaUpdateOutcome> UpdateAsync() => Start(RunFromLogAsync);

    public Task<GachaUpdateOutcome> UpdateAsync(GachaLink link) =>
        Start(() => RunWithLinkAsync(link, GachaLinkSource.Manual));

    public GachaUpdateOutcome? TakeOutcome()
    {
        lock (_lock)
        {
            var outcome = _outcome;
            _outcome = null;
            return outcome;
        }
    }

    public LoggingEnableOutcome EnableLogging()
    {
        if (watcher.State != GameRunState.NotRunning)
        {
            return new LoggingEnableOutcome(LoggingEnableKind.GameRunning);
        }

        if (locator.Locate() is not { } directory)
        {
            return new LoggingEnableOutcome(LoggingEnableKind.NoGameDirectory);
        }

        try
        {
            return logReader.EnableLogging(directory) is { } backup
                ? new LoggingEnableOutcome(LoggingEnableKind.Enabled, backup)
                : new LoggingEnableOutcome(LoggingEnableKind.AlreadyEnabled);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new LoggingEnableOutcome(LoggingEnableKind.Failed, Error: e.Message);
        }
    }

    private Task<GachaUpdateOutcome> Start(Func<Task<GachaUpdateOutcome>> run)
    {
        TaskCompletionSource<GachaUpdateOutcome> running;
        lock (_lock)
        {
            if (_running is not null)
            {
                return _running.Task;
            }

            running = _running = new TaskCompletionSource<GachaUpdateOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
            _completedPools = null;
            _outcome = null;
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
        _ = Task.Run(() => RunAndFinishAsync(run, running));
        return running.Task;
    }

    private async Task RunAndFinishAsync(Func<Task<GachaUpdateOutcome>> run, TaskCompletionSource<GachaUpdateOutcome> running)
    {
        GachaUpdateOutcome outcome;
        try
        {
            outcome = await run();
        }
        catch (Exception e)
        {
            outcome = new GachaUpdateOutcome(GachaUpdateKind.Failed, Error: e.Message);
        }

        lock (_lock)
        {
            _running = null;
            _outcome = outcome;
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
        running.SetResult(outcome);
    }

    private async Task<GachaUpdateOutcome> RunFromLogAsync()
    {
        var directory = locator.Locate();
        var fromLog = directory is null ? null : logReader.FindLink(directory);
        if (fromLog is { Status: GachaLinkStatus.Found, Link: { } link })
        {
            return await RunWithLinkAsync(link, GachaLinkSource.Log);
        }

        var guidance = fromLog?.Status switch
        {
            null => GachaUpdateKind.NoGameDirectory,
            GachaLinkStatus.LoggingDisabled => GachaUpdateKind.LoggingDisabled,
            GachaLinkStatus.LogUnreadable => GachaUpdateKind.LogUnreadable,
            _ => GachaUpdateKind.NeedOpenRecord,
        };

        if (sync.GetSavedLink() is not { } saved)
        {
            return new GachaUpdateOutcome(guidance);
        }

        var outcome = await RunWithLinkAsync(saved, GachaLinkSource.Saved);
        return outcome is { Kind: GachaUpdateKind.SyncFailed, Sync.Failure.Status: GachaApiStatus.ServerError }
            ? new GachaUpdateOutcome(guidance, GachaLinkSource.Saved, outcome.Sync, SavedLinkExpired: true)
            : outcome;
    }

    private async Task<GachaUpdateOutcome> RunWithLinkAsync(GachaLink link, GachaLinkSource source)
    {
        SetCompleted(0);
        var result = await sync.SyncAsync(link, new ProgressSink(this));
        if (!result.Succeeded)
        {
            return new GachaUpdateOutcome(GachaUpdateKind.SyncFailed, source, result);
        }

        var kind = result.Added > 0 ? GachaUpdateKind.Updated
            : result.Fetched.Values.Sum() > 0 ? GachaUpdateKind.UpToDate
            : GachaUpdateKind.NoRecords;
        return new GachaUpdateOutcome(kind, source, result);
    }

    private void SetCompleted(int pools)
    {
        lock (_lock)
        {
            _completedPools = pools;
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private sealed class ProgressSink(GachaUpdater owner) : IProgress<int>
    {
        public void Report(int value) => owner.SetCompleted(value);
    }
}