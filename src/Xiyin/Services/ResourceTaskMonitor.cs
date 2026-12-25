using Microsoft.UI.Dispatching;
using Xiyin.Core.Game;
using Xiyin.Core.Resource;

namespace Xiyin.Services;

// 界面进程里的资源任务状态：把后台推来的进度转到界面线程，任务结束时更新游戏信息并留下提示
public sealed class ResourceTaskMonitor(
    IResourceTaskClient client,
    IGameInstallStore installs,
    IResourceCheckService checks,
    IResourceModeRequests modes)
{
    private DispatcherQueue? _dispatcher;
    private ResourceProgress? _last;
    private Notice? _pendingNotice;

    public ResourceProgress? Current { get; private set; }

    public bool IsConnected { get; private set; }

    // 进行中的更新、修复、安装会改游戏文件，这时不能启动游戏；预下载不影响
    public bool BlocksLaunch => Current is { Status: ResourceTaskStatus.Running, Operation: not ResourceOperation.Predownload };

    // 在界面线程触发
    public event EventHandler? Changed;

    // 任务结束，有新提示
    public event EventHandler? NoticePending;

    // 刚结束的任务的结果，资源管理页显示
    public Notice? LastResult { get; private set; }

    public void Start(DispatcherQueue dispatcher)
    {
        if (_dispatcher is not null)
        {
            return;
        }

        _dispatcher = dispatcher;
        client.Changed += () => dispatcher.TryEnqueue(Apply);
        client.Start();
    }

    // 取出待显示的提示（只显示一次）
    public Notice? TakeNotice()
    {
        var notice = _pendingNotice;
        _pendingNotice = null;
        return notice;
    }

    public void ClearLastResult() => LastResult = null;

    public Task<bool> StartAsync(ResourceOperation operation, string? targetVersion)
    {
        LastResult = null;
        return client.StartTaskAsync(operation, targetVersion);
    }

    // 预下载、更新：先把选的模式交给后台，任务开始时读取
    public Task<bool> StartAsync(ResourceOperation operation, string targetVersion, ResourceMode mode)
    {
        modes.Set(targetVersion, mode);
        return StartAsync(operation, targetVersion);
    }

    public Task<bool> PauseAsync() => client.PauseAsync();

    public Task<bool> ResumeAsync() => client.ResumeAsync();

    // 只清除任务，已下载的文件保留
    public Task<bool> CancelAsync() => client.CancelAsync();

    // 用户取消：已下载的文件稍后删除
    public Task<bool> CancelAndDiscardAsync()
    {
        LastResult = null;
        return client.CancelAndDiscardAsync();
    }

    public Task<bool> DeleteDiscardedAsync() => client.DeleteDiscardedAsync();

    private void Apply()
    {
        var progress = client.Current;
        var previous = _last;
        _last = progress;
        IsConnected = client.IsConnected;

        // 完成的任务不再显示在任务卡里
        Current = progress is { Status: ResourceTaskStatus.Completed } ? null : progress;

        if (progress is { Status: ResourceTaskStatus.Completed or ResourceTaskStatus.Failed } finished
            && previous?.Status != finished.Status)
        {
            OnFinished(finished);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnFinished(ResourceProgress progress)
    {
        if (ResourceText.Finished(progress) is { } notice)
        {
            _pendingNotice = notice;
            LastResult = notice;
        }

        if (progress.Status == ResourceTaskStatus.Completed)
        {
            if (progress.Operation is ResourceOperation.Update or ResourceOperation.Install)
            {
                installs.Reimport();
            }

            // 确认结果，后台清除任务；版本变了重新检查
            _ = client.CancelAsync();
            _ = RecheckAsync();
        }

        NoticePending?.Invoke(this, EventArgs.Empty);
    }

    private async Task RecheckAsync()
    {
        try
        {
            await Task.Run(() => checks.CheckAsync());
        }
        catch (Exception)
        {
        }

        _dispatcher?.TryEnqueue(() => Changed?.Invoke(this, EventArgs.Empty));
    }
}
