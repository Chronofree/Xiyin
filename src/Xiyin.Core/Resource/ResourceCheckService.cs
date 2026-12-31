using System.Diagnostics;
using Xiyin.Core.Game;
using Xiyin.Core.Logging;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Resource;

public interface IResourceCheckService
{
    // 最近一次检查的结果（包括上次运行时保存的）；检查失败时保留还能用的上次结果。
    // 本机的包体或版本已经和检查时不同，就不能再用，返回 null
    ResourceCheckResult? Last { get; }

    // 本次运行里最近一次检查是否失败
    bool LastFailed { get; }

    // 每次检查结束时触发，在线程池上调用
    event Action? Completed;

    // 没检查过、上次失败或距上次超过 maxAge
    bool NeedsCheck(TimeSpan maxAge);

    // 读取清单并比较版本；同时只检查一次
    Task<ResourceCheckResult> CheckAsync(CancellationToken cancellationToken = default);
}

// manifests 不为空时，有新版本或可以预下载就读补丁清单，算出精简模式的大小
public sealed class ResourceCheckService(
    IGameInstallStore installs,
    ISettingStore settings,
    IResourceIndexSource source,
    TimeProvider time,
    IResourceManifestSource? manifests = null) : IResourceCheckService
{
    public static readonly TimeSpan PageInterval = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan HomeInterval = TimeSpan.FromMinutes(30);

    private readonly object _lock = new();
    private Task<ResourceCheckResult>? _running;
    private ResourceCheckResult? _last;
    private bool _loaded;
    private bool _lastFailed;

    public event Action? Completed;

    public ResourceCheckResult? Last => Saved is { } last && MatchesInstall(last) ? last : null;

    // 不靠“有没有同步”判断：后台和界面是两个进程，另一个可能先同步过了
    private bool MatchesInstall(ResourceCheckResult last) =>
        installs.Get() is not { } info
        || (last.LocalVersion == InstalledPacks.LowestOf(info.Bundles)
            && (last.Bundle ?? "") == InstalledPacks.NamesOf(info.Bundles));

    private ResourceCheckResult? Saved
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

    public bool LastFailed
    {
        get
        {
            lock (_lock)
            {
                return _lastFailed;
            }
        }
    }

    public bool NeedsCheck(TimeSpan maxAge) =>
        LastFailed
        || Last is not { } last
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
        Log.Info("资源", "开始检查更新");
        var result = await EvaluateAsync(cancellationToken);
        Log.Info("资源", Describe(result));
        var keepsLast = KeepsLast(result);
        if (keepsLast)
        {
            Log.Info("资源", "沿用上次的检查结果");
        }
        else
        {
            settings.Set(SettingKeys.ResourceLastCheck, ResourceCheckJson.Write(result));
        }

        lock (_lock)
        {
            _lastFailed = result.State == ResourceCheckState.Failed;
            if (!keepsLast)
            {
                _last = result;
                _loaded = true;
            }
        }

        Completed?.Invoke();
        return result;
    }

    // 这次失败，而上次成功的结果还对得上现在的包体和版本
    private bool KeepsLast(ResourceCheckResult result) =>
        result.State == ResourceCheckState.Failed
        && Last is { State: not ResourceCheckState.Failed } last
        && last.Bundle == result.Bundle
        && last.LocalVersion == result.LocalVersion;

    // 日志里的一行结果；没有目标版本时只写当前版本
    public static string Describe(ResourceCheckResult result)
    {
        var versions = (result.LocalVersion, result.TargetVersion) switch
        {
            ({ Length: > 0 } local, { Length: > 0 } target) => $" {local} → {target}",
            ({ Length: > 0 } local, _) => $"（当前 {local}）",
            _ => "",
        };

        return $"检查更新：{result.State}{versions}"
            + (result.PackPlans.Count > 0 ? $" · 下载约 {ResourceText.Size(result.DownloadBytes)}" : "")
            + (result.Minimal is { } minimal ? $" · 精简约 {ResourceText.Size(minimal.DownloadBytes)}" : "");
    }

    private async Task<ResourceCheckResult> EvaluateAsync(CancellationToken cancellationToken)
    {
        installs.Sync();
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

        var watch = Stopwatch.StartNew();
        var index = await source.GetAsync(cancellationToken);
        var indexTime = watch.ElapsedMilliseconds;
        if (index is null)
        {
            Log.Warning("资源", $"读取清单失败，用时 {indexTime} 毫秒");
            return new ResourceCheckResult(ResourceCheckState.Failed, time.GetUtcNow(), names, localVersion);
        }

        var result = ResourceUpdatePlanner.Plan(index, info.Bundles, time.GetUtcNow());
        if (Reusable(result) is { } cached)
        {
            Log.Info("资源", $"读取清单用时 {indexTime} 毫秒，补丁没变，沿用上次的精简大小");
            return result with { Minimal = cached };
        }

        watch.Restart();
        var minimal = await MinimalOfAsync(result, index, info.Bundles, cancellationToken);
        Log.Info("资源", $"读取清单用时 {indexTime} 毫秒，补丁清单用时 {watch.ElapsedMilliseconds} 毫秒");
        return result with { Minimal = minimal };
    }

    // 补丁清单不会变：状态、目标版本和各资源包的补丁都和上次一样时，沿用上次算好的精简大小
    private MinimalSizes? Reusable(ResourceCheckResult result) =>
        Last is { Minimal: { } minimal } last
        && last.State == result.State
        && last.TargetVersion == result.TargetVersion
        && last.PackPlans.SequenceEqual(result.PackPlans)
            ? minimal
            : null;

    // 读不到补丁清单、或者都没有精简标记时为 null；没有补丁的资源包按完整大小算
    private async Task<MinimalSizes?> MinimalOfAsync(
        ResourceCheckResult result, LauncherIndex index, IReadOnlyList<ResourceBundle> bundles, CancellationToken cancellationToken)
    {
        var release = result.State switch
        {
            ResourceCheckState.UpdateAvailable => index.Current,
            ResourceCheckState.PredownloadAvailable => index.Predownload,
            _ => null,
        };
        if (manifests is null || release is null || InstalledPacks.Resolve(release, bundles) is not { } installed)
        {
            return null;
        }

        // 各资源包的补丁清单同时读取
        async Task<(long Download, long MaxFile, bool Marked)> SizeOfAsync(PackPlan plan)
        {
            var patch = plan.UsesPatch
                ? installed.Packs.FirstOrDefault(p => p.Name == plan.Pack)?.PatchFrom(plan.FromVersion)
                : null;
            if (patch is null)
            {
                return (plan.DownloadBytes, 0, false);
            }

            var manifest = await manifests.GetPatchAsync(index.CdnUrls, patch.IndexFile, patch.IndexFileMd5, cancellationToken);
            var (download, maxFile) = MinimalSizes.Of(manifest);
            return (download, maxFile, manifest.MinimalExcludes.Count > 0);
        }

        (long Download, long MaxFile, bool Marked)[] sizes;
        try
        {
            sizes = await Task.WhenAll(result.PackPlans.Select(SizeOfAsync));
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            Log.Warning("资源", "读取补丁清单失败，不显示精简大小", e);
            return null;
        }

        var total = sizes.Sum(s => s.Download);
        return sizes.Any(s => s.Marked)
            ? new MinimalSizes(total, total + sizes.Select(s => s.MaxFile).DefaultIfEmpty().Max())
            : null;
    }
}
