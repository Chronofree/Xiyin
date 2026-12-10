namespace Xiyin.Core.Resource;

// 一个资源任务：继续时整个重新执行，已完成的文件由任务自己跳过
public sealed record ResourceJob(
    ResourceOperation Operation,
    string? TargetVersion,
    Func<ResourceTaskContext, CancellationToken, Task> Run);

public sealed class ResourceTaskContext(TimeProvider time, Action onStageChanged)
{
    public ResourceStage Stage { get; private set; } = ResourceStage.Preparing;

    public TransferProgress Transfer { get; private set; } = new(0, time);

    // 修复：发现并修复的文件数
    public int? AffectedFiles { get; set; }

    // 进入新阶段，进度从 0 开始
    public void SetStage(ResourceStage stage, long totalBytes = 0)
    {
        Transfer = new TransferProgress(totalBytes, time);
        Stage = stage;
        onStageChanged();
    }
}

public interface IResourceTaskRunner
{
    // 没有任务时为 null；进度按需读取
    ResourceProgress? Current { get; }

    // 开始、暂停、完成、出错、阶段变化时触发
    event Action? Changed;

    // 已有任务在执行时返回 false
    bool Start(ResourceJob job);

    void Pause();

    // 暂停或出错的任务重新执行
    bool Resume();

    // 停止并清除任务
    void Cancel();

    // 等当前这次执行结束（测试和退出时用）
    Task WaitAsync();
}

public sealed class ResourceTaskRunner(TimeProvider time) : IResourceTaskRunner
{
    private readonly object _lock = new();
    private ResourceJob? _job;
    private ResourceTaskContext? _context;
    private CancellationTokenSource? _cancellation;
    private Task _running = Task.CompletedTask;
    private ResourceTaskStatus _status;
    private bool _cancelRequested;
    private ResourceError _error;
    private string? _errorDetail;

    public event Action? Changed;

    public ResourceProgress? Current
    {
        get
        {
            lock (_lock)
            {
                return _job is null || _context is null
                    ? null
                    : new ResourceProgress(
                        _job.Operation,
                        _job.TargetVersion,
                        _status,
                        _context.Stage,
                        _context.Transfer.Sample(),
                        _error,
                        _errorDetail,
                        _context.AffectedFiles);
            }
        }
    }

    public bool Start(ResourceJob job)
    {
        lock (_lock)
        {
            if (_job is not null && _status == ResourceTaskStatus.Running)
            {
                return false;
            }

            _job = job;
            BeginLocked();
        }

        Changed?.Invoke();
        return true;
    }

    public void Pause()
    {
        lock (_lock)
        {
            if (_status == ResourceTaskStatus.Running)
            {
                _cancellation?.Cancel();
            }
        }
    }

    public bool Resume()
    {
        lock (_lock)
        {
            if (_job is null || _status is not (ResourceTaskStatus.Paused or ResourceTaskStatus.Failed))
            {
                return false;
            }

            BeginLocked();
        }

        Changed?.Invoke();
        return true;
    }

    public void Cancel()
    {
        bool notify;
        lock (_lock)
        {
            if (_job is null)
            {
                return;
            }

            if (_status == ResourceTaskStatus.Running)
            {
                _cancelRequested = true;
                _cancellation?.Cancel();
                return;
            }

            _job = null;
            _context = null;
            notify = true;
        }

        if (notify)
        {
            Changed?.Invoke();
        }
    }

    public Task WaitAsync()
    {
        lock (_lock)
        {
            return _running;
        }
    }

    private void BeginLocked()
    {
        _cancellation?.Dispose();
        _cancellation = new CancellationTokenSource();
        _context = new ResourceTaskContext(time, () => Changed?.Invoke());
        _status = ResourceTaskStatus.Running;
        _cancelRequested = false;
        _error = ResourceError.None;
        _errorDetail = null;
        _running = RunAsync(_job!, _context, _cancellation.Token);
    }

    private async Task RunAsync(ResourceJob job, ResourceTaskContext context, CancellationToken token)
    {
        await Task.Yield();
        ResourceTaskStatus status;
        var error = ResourceError.None;
        string? detail = null;
        try
        {
            await job.Run(context, token);
            status = ResourceTaskStatus.Completed;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            status = ResourceTaskStatus.Paused;
        }
        catch (Exception e)
        {
            status = ResourceTaskStatus.Failed;
            error = ResourceErrors.Classify(e);
            detail = (e as ResourceTaskException)?.Detail;
        }

        lock (_lock)
        {
            if (!ReferenceEquals(_job, job) || !ReferenceEquals(_context, context))
            {
                return;
            }

            if (_cancelRequested)
            {
                _job = null;
                _context = null;
            }
            else
            {
                _status = status;
                _error = error;
                _errorDetail = detail;
            }
        }

        Changed?.Invoke();
    }
}
