using Xiyin.Core.Logging;

namespace Xiyin.Core.Resource;

// 后台进程用：用户取消任务后，已下载的文件留一会儿再删，点错了可以继续下载
public sealed class DownloadDiscarder(
    IResourceTaskRunner runner,
    StagedDownloads staged,
    PendingDiscardStore store,
    TimeProvider time) : IDisposable
{
    public static readonly TimeSpan Delay = TimeSpan.FromMinutes(10);

    private const string Category = "资源";
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(10);

    // 开始任务和删除文件不能同时进行
    private readonly object _lock = new();
    private ITimer? _timer;
    private ResourceProgress? _stopping;

    // 待删除的文件有变化
    public event Action? Changed;

    // 后台启动时调用：上次没来得及删的，到时间就删
    public void Start()
    {
        lock (_lock)
        {
            _timer ??= time.CreateTimer(_ => Tick(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            Schedule(store.Get() is not null);
        }

        Tick();
    }

    public void Dispose() => _timer?.Dispose();

    // 开始任务；用到待删除的文件时不再删除
    public bool StartTask(ResourceJob job)
    {
        var folder = staged.FolderOf(job.Operation, job.TargetVersion);
        lock (_lock)
        {
            if (!runner.Start(job))
            {
                return false;
            }

            if (store.Get() is not { } pending
                || (folder is not null && !DownloadDirectory.Overlaps(folder, pending.Folder)))
            {
                return true;
            }

            ClearLocked();
            Log.Info(Category, "重新开始任务，不再删除已下载的文件");
        }

        Changed?.Invoke();
        return true;
    }

    // 用户取消任务：等任务停下，再记下要删除的文件
    public async Task CancelAsync()
    {
        lock (_lock)
        {
            _stopping = runner.Current is { Status: not ResourceTaskStatus.Completed } current ? current : null;
        }

        runner.Cancel();
        await runner.WaitAsync();
        Stopped();
    }

    // 立即删除
    public void DeleteNow()
    {
        lock (_lock)
        {
            if (store.Get() is not { } pending)
            {
                return;
            }

            DeleteLocked(pending);
        }

        Changed?.Invoke();
    }

    // 从托盘退出：不留到下次
    public void DeleteOnExit()
    {
        Stopped();
        DeleteNow();
    }

    // 到时间就删除
    public void Tick()
    {
        try
        {
            lock (_lock)
            {
                if (store.Get() is not { } pending)
                {
                    Schedule(false);
                    return;
                }

                if (!pending.IsDue(time.GetUtcNow()))
                {
                    return;
                }

                DeleteLocked(pending);
            }

            Changed?.Invoke();
        }
        catch (Exception e)
        {
            // 定时器里的异常会结束进程，下次再试
            Log.Warning(Category, "删除已下载的文件时出错", e);
        }
    }

    private void Stopped()
    {
        lock (_lock)
        {
            if (_stopping is not { } task)
            {
                return;
            }

            _stopping = null;

            // 没能停下，或者又开始了别的任务
            if (runner.Current is not null
                || staged.Find(task.Operation, task.TargetVersion) is not { IsReplacing: false } files)
            {
                return;
            }

            // 上一个取消的任务还没删，先删掉
            if (store.Get() is { } previous && !DownloadDirectory.Overlaps(previous.Folder, files.Folder))
            {
                DeleteLocked(previous);
            }

            var pending = new PendingDiscard(
                task.Operation, task.TargetVersion, files.Folder, ResourceText.DownloadedBytes(task), time.GetUtcNow() + Delay);
            store.Set(pending);
            Schedule(true);
            Log.Info(Category, $"任务已取消，{Delay.TotalMinutes:0} 分钟后删除已下载的文件");
        }

        Changed?.Invoke();
    }

    private void DeleteLocked(PendingDiscard pending)
    {
        if (DownloadDirectory.Remove(pending.Folder))
        {
            Log.Info(Category, "已删除取消的任务下载的文件");
        }
        else
        {
            Log.Warning(Category, "取消的任务下载的文件没能全部删除");
        }

        if (pending.Operation == ResourceOperation.Install)
        {
            staged.ForgetEmptyInstall();
        }

        ClearLocked();
    }

    private void ClearLocked()
    {
        store.Clear();
        Schedule(false);
    }

    // 没有待删除的文件时定时器不运行
    private void Schedule(bool enabled)
    {
        var interval = enabled ? TickInterval : Timeout.InfiniteTimeSpan;
        _timer?.Change(interval, interval);
    }
}
