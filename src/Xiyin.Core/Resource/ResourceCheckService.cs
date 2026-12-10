using Xiyin.Core.Game;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Resource;

public interface IResourceCheckService
{
    // 最近一次检查的结果（包括上次运行时保存的）
    ResourceCheckResult? Last { get; }

    // 没检查过、上次失败或距上次超过 maxAge
    bool NeedsCheck(TimeSpan maxAge);

    // 读取清单并比较版本；同时只检查一次
    Task<ResourceCheckResult> CheckAsync(CancellationToken cancellationToken = default);
}

public sealed class ResourceCheckService(
    IGameInstallStore installs,
    ISettingStore settings,
    IResourceIndexSource source,
    TimeProvider time) : IResourceCheckService
{
    public static readonly TimeSpan PageInterval = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan HomeInterval = TimeSpan.FromMinutes(30);

    private readonly object _lock = new();
    private Task<ResourceCheckResult>? _running;
    private ResourceCheckResult? _last;
    private bool _loaded;

    public ResourceCheckResult? Last
    {
        get
        {
            lock (_lock)
            {
                if (!_loaded)
                {
                    _last = ResourceCheckJson.Parse(settings.Get(SettingKeys.ResourceLastCheck));
                    _loaded = true;
                }

                return _last;
            }
        }
    }

    public bool NeedsCheck(TimeSpan maxAge) =>
        Last is not { } last
        || last.State == ResourceCheckState.Failed
        || time.GetUtcNow() - last.CheckedAt >= maxAge;

    public Task<ResourceCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            if (_running is { IsCompleted: false } running)
            {
                return running;
            }

            _running = RunAsync(cancellationToken);
            return _running;
        }
    }

    private async Task<ResourceCheckResult> RunAsync(CancellationToken cancellationToken)
    {
        await Task.Yield();
        var result = await EvaluateAsync(cancellationToken);
        settings.Set(SettingKeys.ResourceLastCheck, ResourceCheckJson.Write(result));
        lock (_lock)
        {
            _last = result;
            _loaded = true;
        }

        return result;
    }

    private async Task<ResourceCheckResult> EvaluateAsync(CancellationToken cancellationToken)
    {
        if (installs.Get() is not { } info)
        {
            return new ResourceCheckResult(ResourceCheckState.GameNotFound, time.GetUtcNow());
        }

        // 装了几个包体就一起检查
        var names = InstalledPacks.NamesOf(info.Bundles);
        if (InstalledPacks.LowestOf(info.Bundles) is not { } localVersion)
        {
            return new ResourceCheckResult(ResourceCheckState.BundleUnknown, time.GetUtcNow(), names);
        }

        var index = await source.GetAsync(cancellationToken);
        return index is null
            ? new ResourceCheckResult(ResourceCheckState.Failed, time.GetUtcNow(), names, localVersion)
            : ResourceUpdatePlanner.Plan(index, info.Bundles, time.GetUtcNow());
    }
}
