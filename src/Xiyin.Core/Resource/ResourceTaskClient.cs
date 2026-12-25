using System.IO.Pipes;

namespace Xiyin.Core.Resource;

// 界面进程用：资源任务在后台进程执行，这里只发指令、收进度
public interface IResourceTaskClient
{
    bool IsConnected { get; }

    // 没有任务或没连上时为 null
    ResourceProgress? Current { get; }

    // 收到进度或连接状态变化时触发，在线程池上调用
    event Action? Changed;

    // 开始连接后台进程，断开后自动重连
    void Start();

    // 已有任务在进行、没连上或超时返回 false
    Task<bool> StartTaskAsync(ResourceOperation operation, string? targetVersion, CancellationToken cancellationToken = default);

    Task<bool> PauseAsync(CancellationToken cancellationToken = default);

    Task<bool> ResumeAsync(CancellationToken cancellationToken = default);

    // 进行中的任务停止并清除；已结束的任务（完成、出错）清除
    Task<bool> CancelAsync(CancellationToken cancellationToken = default);

    // 用户取消：停止任务，已下载的文件稍后删除
    Task<bool> CancelAndDiscardAsync(CancellationToken cancellationToken = default);

    // 立即删除取消的任务下载的文件
    Task<bool> DeleteDiscardedAsync(CancellationToken cancellationToken = default);
}

public sealed class ResourceTaskClient : IResourceTaskClient, IDisposable
{
    public static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

    private readonly string _pipeName;
    private readonly object _lock = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Dictionary<int, TaskCompletionSource<bool>> _pending = [];
    private ResourcePipeConnection? _connection;
    private ResourceProgress? _current;
    private Task? _loop;
    private int _nextId;

    // settings 不为空时，限速改了通知后台进程
    public ResourceTaskClient(string pipeName, IResourceSettings? settings = null)
    {
        _pipeName = pipeName;
        if (settings is not null)
        {
            settings.SpeedLimitChanged += OnSpeedLimitChanged;
        }
    }

    public event Action? Changed;

    private void OnSpeedLimitChanged(long? limit) =>
        _ = SendAsync(new ResourceCommand(ResourceCommandKind.Settings), default);

    public bool IsConnected
    {
        get
        {
            lock (_lock)
            {
                return _connection is not null;
            }
        }
    }

    public ResourceProgress? Current
    {
        get
        {
            lock (_lock)
            {
                return _current;
            }
        }
    }

    public void Start()
    {
        lock (_lock)
        {
            _loop ??= Task.Run(() => RunAsync(_stop.Token));
        }
    }

    public Task<bool> StartTaskAsync(ResourceOperation operation, string? targetVersion, CancellationToken cancellationToken = default) =>
        RequestAsync(id => new ResourceCommand(ResourceCommandKind.Start, id, operation, targetVersion), cancellationToken);

    public Task<bool> PauseAsync(CancellationToken cancellationToken = default) =>
        RequestAsync(id => new ResourceCommand(ResourceCommandKind.Pause, id), cancellationToken);

    public Task<bool> ResumeAsync(CancellationToken cancellationToken = default) =>
        RequestAsync(id => new ResourceCommand(ResourceCommandKind.Resume, id), cancellationToken);

    public Task<bool> CancelAsync(CancellationToken cancellationToken = default) =>
        RequestAsync(id => new ResourceCommand(ResourceCommandKind.Cancel, id), cancellationToken);

    public Task<bool> CancelAndDiscardAsync(CancellationToken cancellationToken = default) =>
        RequestAsync(id => new ResourceCommand(ResourceCommandKind.CancelAndDiscard, id), cancellationToken);

    public Task<bool> DeleteDiscardedAsync(CancellationToken cancellationToken = default) =>
        RequestAsync(id => new ResourceCommand(ResourceCommandKind.DeleteDiscarded, id), cancellationToken);

    public void Dispose()
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        _stop.Cancel();
        try
        {
            _loop?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
        }
    }

    private async Task RunAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeClientStream(
                    ".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.ConnectAsync((int)ConnectTimeout.TotalMilliseconds, token);
                await ServeAsync(pipe, token);
            }
            catch (Exception e) when (!token.IsCancellationRequested
                && e is IOException or TimeoutException or UnauthorizedAccessException or ObjectDisposedException)
            {
                // 后台进程还没启动或已退出，稍后重连
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }

            try
            {
                await Task.Delay(RetryDelay, token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task ServeAsync(Stream stream, CancellationToken token)
    {
        using var connection = new ResourcePipeConnection(stream);
        lock (_lock)
        {
            _connection = connection;
        }

        try
        {
            while (await connection.ReadLineAsync(token) is { } line)
            {
                switch (ResourcePipeCodec.ParseServerMessage(line))
                {
                    case ResourceProgressMessage progress:
                        lock (_lock)
                        {
                            _current = progress.Progress;
                        }

                        Changed?.Invoke();
                        break;

                    case ResourceReplyMessage reply:
                        TaskCompletionSource<bool>? waiting;
                        lock (_lock)
                        {
                            _pending.Remove(reply.Id, out waiting);
                        }

                        waiting?.TrySetResult(reply.Ok);
                        break;
                }
            }
        }
        finally
        {
            Disconnected(connection);
        }
    }

    private void Disconnected(ResourcePipeConnection connection)
    {
        List<TaskCompletionSource<bool>> waiting;
        lock (_lock)
        {
            if (!ReferenceEquals(_connection, connection))
            {
                return;
            }

            _connection = null;
            _current = null;
            waiting = [.. _pending.Values];
            _pending.Clear();
        }

        foreach (var item in waiting)
        {
            item.TrySetResult(false);
        }

        Changed?.Invoke();
    }

    private async Task<bool> RequestAsync(Func<int, ResourceCommand> create, CancellationToken cancellationToken)
    {
        var id = Interlocked.Increment(ref _nextId);
        var reply = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lock)
        {
            if (_connection is null)
            {
                return false;
            }

            _pending[id] = reply;
        }

        try
        {
            return await SendAsync(create(id), cancellationToken)
                && await reply.Task.WaitAsync(ReplyTimeout, cancellationToken);
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            lock (_lock)
            {
                _pending.Remove(id);
            }
        }
    }

    private async Task<bool> SendAsync(ResourceCommand command, CancellationToken cancellationToken)
    {
        ResourcePipeConnection? connection;
        lock (_lock)
        {
            connection = _connection;
        }

        if (connection is null)
        {
            return false;
        }

        try
        {
            await connection.WriteLineAsync(ResourcePipeCodec.Write(command), cancellationToken);
            return true;
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            return false;
        }
    }
}
