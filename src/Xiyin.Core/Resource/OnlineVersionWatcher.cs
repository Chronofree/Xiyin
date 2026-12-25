using Xiyin.Core.Logging;

namespace Xiyin.Core.Resource;

// 检查更新时发现官方开放了新版本就通知，用来换新一期的壁纸
public sealed class OnlineVersionWatcher
{
    private readonly IResourceCheckService _checks;
    private readonly object _lock = new();
    private string? _version;

    // 上次的结果太旧时不作为起点：打开主界面时会重新检查，壁纸也是那时读的
    public OnlineVersionWatcher(IResourceCheckService checks)
    {
        _checks = checks;
        _version = checks.NeedsCheck(ResourceCheckService.HomeInterval) ? null : checks.Last?.OnlineVersion;
        checks.Completed += OnCompleted;
    }

    // 在线程池上调用
    public event Action? Changed;

    private void OnCompleted()
    {
        if (_checks.LastFailed || _checks.Last?.OnlineVersion is not { } version)
        {
            return;
        }

        string? previous;
        lock (_lock)
        {
            previous = _version;
            _version = version;
        }

        if (previous is null || !ResourceUpdatePlanner.IsNewer(version, previous))
        {
            return;
        }

        Log.Info("资源", $"官方开放了新版本：{previous} → {version}");
        Changed?.Invoke();
    }
}
