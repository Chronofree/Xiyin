namespace Xiyin.Core.Screenshot;

public sealed class ScreenshotFolderWatcher : IDisposable
{
    public static readonly TimeSpan DefaultQuiet = TimeSpan.FromSeconds(1);

    private readonly TimeSpan _quiet;
    private readonly Timer _timer;
    private FileSystemWatcher? _watcher;
    private volatile bool _disposed;

    public event EventHandler? Changed;

    public bool IsWatching => _watcher is not null;

    public ScreenshotFolderWatcher(string folder, TimeSpan? quiet = null)
    {
        _quiet = quiet ?? DefaultQuiet;
        _timer = new Timer(static state => ((ScreenshotFolderWatcher)state!).OnQuiet(), this,
            Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        if (!Directory.Exists(folder))
        {
            return;
        }

        try
        {
            var watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            watcher.Created += OnFileEvent;
            watcher.Deleted += OnFileEvent;
            watcher.Changed += OnFileEvent;
            watcher.Renamed += OnRenamed;
            watcher.Error += OnError;
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            _watcher = null;
        }
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        if (ScreenshotFormats.IsImage(e.FullPath))
        {
            Poke();
        }
    }

    private void OnRenamed(object sender, RenamedEventArgs e)
    {
        if (ScreenshotFormats.IsImage(e.FullPath) || ScreenshotFormats.IsImage(e.OldFullPath))
        {
            Poke();
        }
    }

    private void OnError(object sender, ErrorEventArgs e) => Poke();

    private void Poke()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            _timer.Change(_quiet, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // 已释放
        }
    }

    private void OnQuiet()
    {
        if (!_disposed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_watcher is { } watcher)
        {
            watcher.EnableRaisingEvents = false;
            watcher.Created -= OnFileEvent;
            watcher.Deleted -= OnFileEvent;
            watcher.Changed -= OnFileEvent;
            watcher.Renamed -= OnRenamed;
            watcher.Error -= OnError;
            watcher.Dispose();
            _watcher = null;
        }

        _timer.Dispose();
    }
}