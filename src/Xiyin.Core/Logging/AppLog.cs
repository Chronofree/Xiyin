using System.Globalization;
using System.Text;
using System.Threading.Channels;

namespace Xiyin.Core.Logging;

// 写日志文件：排队后在后台按顺序写入；每个进程一个文件，按天分开，超过上限后只再写一行提示
public sealed class AppLog : IDisposable
{
    private static readonly TimeSpan DisposeWait = TimeSpan.FromSeconds(3);

    private readonly Channel<Entry> _queue = Channel.CreateUnbounded<Entry>(new UnboundedChannelOptions { SingleReader = true });
    private readonly string _folder;
    private readonly string _role;
    private readonly TimeProvider _time;
    private readonly long _maxFileBytes;
    private readonly Task _writer;
    private string? _cappedPath;

    private sealed record Entry(DateTimeOffset Time, string? Text, TaskCompletionSource? Done);

    public AppLog(string folder, string role, TimeProvider time, long maxFileBytes = LogFiles.MaxFileBytes)
    {
        _folder = folder;
        _role = role;
        _time = time;
        _maxFileBytes = maxFileBytes;
        _writer = Task.Run(WriteLoopAsync);
    }

    public void Write(LogSeverity severity, string category, string message, Exception? exception = null)
    {
        var now = _time.GetLocalNow();
        _queue.Writer.TryWrite(new Entry(now, Format(now, severity, category, message, exception), null));
    }

    // 等已排队的内容写完
    public bool Flush(TimeSpan timeout)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _queue.Writer.TryWrite(new Entry(default, null, done)) && done.Task.Wait(timeout);
    }

    public void Dispose()
    {
        _queue.Writer.TryComplete();
        _writer.Wait(DisposeWait);
    }

    public static string Format(DateTimeOffset time, LogSeverity severity, string category, string message, Exception? exception = null)
    {
        var level = severity switch
        {
            LogSeverity.Warning => "WARN",
            LogSeverity.Error => "ERROR",
            _ => "INFO",
        };
        var text = $"{time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)} [{level}] [{category}] {message}";
        if (exception is not null)
        {
            text += Environment.NewLine + exception;
        }

        return LogRedactor.Redact(text);
    }

    private async Task WriteLoopAsync()
    {
        await foreach (var entry in _queue.Reader.ReadAllAsync())
        {
            if (entry.Text is { } text)
            {
                Append(entry.Time, text);
            }

            entry.Done?.TrySetResult();
        }
    }

    private void Append(DateTimeOffset time, string text)
    {
        var path = LogFiles.PathFor(_folder, _role, time);
        if (path == _cappedPath)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(_folder);
            var length = File.Exists(path) ? new FileInfo(path).Length : 0;
            var bytes = Encoding.UTF8.GetBytes(text + Environment.NewLine);
            if (length + bytes.Length > _maxFileBytes)
            {
                _cappedPath = path;
                bytes = Encoding.UTF8.GetBytes(
                    Format(time, LogSeverity.Warning, "日志", "今天的日志已达到大小上限，之后的内容不再记录") + Environment.NewLine);
            }

            using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            stream.Write(bytes);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
