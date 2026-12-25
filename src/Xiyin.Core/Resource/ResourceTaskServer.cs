using System.IO.Pipes;
using System.Threading.Channels;

namespace Xiyin.Core.Resource;

// 后台进程：通过命名管道接收界面进程的指令，并推送任务进度
public sealed class ResourceTaskServer(
    string pipeName,
    IResourceTaskRunner runner,
    DownloadDiscarder discarder,
    Func<ResourceOperation, string?, ResourceJob> createJob,
    Action onSettingsChanged,
    TimeProvider time) : IDisposable
{
    // 任务进行中每隔这么久推送一次；其他变化立即推送
    public static readonly TimeSpan PushInterval = TimeSpan.FromMilliseconds(500);

    private static readonly TimeSpan AcceptRetryDelay = TimeSpan.FromSeconds(1);

    private readonly CancellationTokenSource _stop = new();
    private Task _accepting = Task.CompletedTask;
    private int _disposed;

    // 在线程池上运行，不占用调用方的线程
    public void Start() => _accepting = Task.Run(() => AcceptAsync(_stop.Token));

    // 可以重复调用（退出时先手动停止，服务容器释放时还会再调用一次）
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _stop.Cancel();
        try
        {
            _accepting.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
        }
    }

    private async Task AcceptAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            var pipe = new NamedPipeServerStream(
                pipeName,
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await pipe.WaitForConnectionAsync(token);
            }
            catch (OperationCanceledException)
            {
                await pipe.DisposeAsync();
                return;
            }
            catch (IOException)
            {
                await pipe.DisposeAsync();
                await DelayAsync(AcceptRetryDelay, token);
                continue;
            }

            _ = Task.Run(() => ServeAsync(pipe, token));
        }
    }

    private async Task ServeAsync(Stream stream, CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
        var wake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
        void OnChanged() => wake.Writer.TryWrite(true);

        runner.Changed += OnChanged;
        discarder.Changed += OnChanged;
        try
        {
            await using (stream)
            {
                using var connection = new ResourcePipeConnection(stream);
                var reading = ReadAsync(connection, linked);
                try
                {
                    await PushAsync(connection, wake.Reader, linked.Token);
                }
                catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
                {
                }

                linked.Cancel();
                await reading;
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
        }
        finally
        {
            runner.Changed -= OnChanged;
            discarder.Changed -= OnChanged;
        }
    }

    private async Task PushAsync(ResourcePipeConnection connection, ChannelReader<bool> wake, CancellationToken token)
    {
        while (true)
        {
            var current = runner.Current;
            await connection.WriteLineAsync(ResourcePipeCodec.Write(new ResourceProgressMessage(current)), token);

            using var wait = current?.Status == ResourceTaskStatus.Running
                ? new CancellationTokenSource(PushInterval, time)
                : new CancellationTokenSource();
            using var both = CancellationTokenSource.CreateLinkedTokenSource(token, wait.Token);
            try
            {
                await wake.ReadAsync(both.Token);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                // 到时间了，推送一次进度
            }
        }
    }

    // 对方断开或出错时结束整个连接
    private async Task ReadAsync(ResourcePipeConnection connection, CancellationTokenSource linked)
    {
        var token = linked.Token;
        try
        {
            while (await connection.ReadLineAsync(token) is { } line)
            {
                if (ResourcePipeCodec.ParseCommand(line) is not { } command)
                {
                    continue;
                }

                var ok = Handle(command);
                if (command.Id != 0)
                {
                    await connection.WriteLineAsync(ResourcePipeCodec.Write(new ResourceReplyMessage(command.Id, ok)), token);
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
        {
        }
        finally
        {
            linked.Cancel();
        }
    }

    private bool Handle(ResourceCommand command)
    {
        switch (command.Kind)
        {
            case ResourceCommandKind.Start:
                ResourceJob job;
                try
                {
                    job = createJob(command.Operation, command.TargetVersion);
                }
                catch (Exception)
                {
                    return false;
                }

                return discarder.StartTask(job);

            case ResourceCommandKind.Pause:
                runner.Pause();
                return true;

            case ResourceCommandKind.Resume:
                return runner.Resume();

            case ResourceCommandKind.Cancel:
                runner.Cancel();
                return true;

            case ResourceCommandKind.CancelAndDiscard:
                // 不等任务停下，先回复
                _ = discarder.CancelAsync();
                return true;

            case ResourceCommandKind.DeleteDiscarded:
                discarder.DeleteNow();
                return true;

            case ResourceCommandKind.Settings:
                onSettingsChanged();
                return true;

            default:
                return false;
        }
    }

    private async Task DelayAsync(TimeSpan delay, CancellationToken token)
    {
        try
        {
            await Task.Delay(delay, time, token);
        }
        catch (OperationCanceledException)
        {
        }
    }
}
