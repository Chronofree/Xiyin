using Xiyin.Core.Logging;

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

    // 进入新阶段，进度从 existingBytes 开始
    public void SetStage(ResourceStage stage, long totalBytes = 0, long existingBytes = 0)
    {
        Transfer = new TransferProgress(totalBytes, time);
        Transfer.AddExisting(existingBytes);
        Stage = stage;
        Log.Info("资源", totalBytes > 0
            ? $"阶段 {stage}，共 {ResourceText.Size(totalBytes)}，已完成 {ResourceText.Size(existingBytes)}"
            : $"阶段 {stage}");
        onStageChanged();
    }

    // 只换阶段名，进度接着算（合成中途改为下载、替换）
    public void ChangeStage(ResourceStage stage)
    {
        if (Stage == stage)
        {
            return;
        }

        Stage = stage;
        Log.Info("资源", $"阶段 {stage}，进度接着算");
        onStageChanged();
    }

    // 恢复上次暂停时的阶段和进度，只用于显示，不触发通知
    public void Restore(ResourceStage stage, long totalBytes, long doneBytes)
    {
        Transfer = new TransferProgress(totalBytes, time);
        Transfer.AddExisting(doneBytes);
        Stage = stage;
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

    // byGame：因游戏运行自动暂停；用户也暂停了时算用户暂停
    void Pause(bool byGame = false);

    // 暂停或出错的任务重新执行
    bool Resume();

    // 停止并清除任务
    void Cancel();

    // 恢复上次退出时暂停的任务，状态为已暂停；已有任务时返回 false
    bool Restore(ResourceJob job, ResourceStage stage, long doneBytes, long totalBytes, bool pausedByGame = false);

    // 等当前这次执行结束（测试和退出时用）
    Task WaitAsync();
}

public sealed class ResourceTaskRunner(TimeProvider time) : IResourceTaskRunner
{
    private const string Category = "资源";

    private readonly object _lock = new();
    private ResourceJob? _job;
    private ResourceTaskContext? _context;
    private CancellationTokenSource? _cancellation;
    private Task _running = Task.CompletedTask;
    private ResourceTaskStatus _status;
    private bool _cancelRequested;
    private bool _pausedByGame;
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
                        _context.AffectedFiles,
                        _status == ResourceTaskStatus.Paused && _pausedByGame);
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

        Log.Info(Category, $"开始 {Describe(job)}");
        Changed?.Invoke();
        return true;
    }

    public void Pause(bool byGame = false)
    {
        lock (_lock)
        {
            if (_status == ResourceTaskStatus.Running)
            {
                // 已经在停止的任务，不能再改成因游戏暂停
                _pausedByGame = byGame && (_pausedByGame || _cancellation is { IsCancellationRequested: false });
                _cancellation?.Cancel();
                return;
            }

            if (byGame || !_pausedByGame || _status != ResourceTaskStatus.Paused)
            {
                return;
            }

            _pausedByGame = false;
        }

        Changed?.Invoke();
    }

    public bool Resume()
    {
        ResourceJob job;
        lock (_lock)
        {
            if (_job is null || _status is not (ResourceTaskStatus.Paused or ResourceTaskStatus.Failed))
            {
                return false;
            }

            job = _job;
            BeginLocked();
        }

        Log.Info(Category, $"继续 {Describe(job)}");
        Changed?.Invoke();
        return true;
    }

    public bool Restore(ResourceJob job, ResourceStage stage, long doneBytes, long totalBytes, bool pausedByGame = false)
    {
        lock (_lock)
        {
            if (_job is not null)
            {
                return false;
            }

            _job = job;
            _context = new ResourceTaskContext(time, () => Changed?.Invoke());
            _context.Restore(stage, totalBytes, doneBytes);
            _status = ResourceTaskStatus.Paused;
            _cancelRequested = false;
            _pausedByGame = pausedByGame;
            _error = ResourceError.None;
            _errorDetail = null;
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

            // 已完成的任务只是清掉，不算取消
            if (_status != ResourceTaskStatus.Completed)
            {
                Log.Info(Category, $"取消 {Describe(_job)}");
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

    private static string Describe(ResourceJob job) => $"{job.Operation} {job.TargetVersion}".TrimEnd();

    private void BeginLocked()
    {
        _cancellation?.Dispose();
        _cancellation = new CancellationTokenSource();
        _context = new ResourceTaskContext(time, () => Changed?.Invoke());
        _status = ResourceTaskStatus.Running;
        _cancelRequested = false;
        _pausedByGame = false;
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
            Log.Warning(Category, $"{Describe(job)} 出错：{error} {detail}".TrimEnd(), e);
        }

        if (status != ResourceTaskStatus.Failed)
        {
            Log.Info(Category, $"{Describe(job)} {(status == ResourceTaskStatus.Completed ? "完成" : "已停止")}");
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
