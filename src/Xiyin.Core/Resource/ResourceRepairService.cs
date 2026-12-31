using Xiyin.Core.Game;

namespace Xiyin.Core.Resource;

public interface IResourceRepairService
{
    // 交给 IResourceTaskRunner 执行
    ResourceJob CreateJob();
}

// 校验修复：按当前版本的清单核对已安装的全部包体，坏的文件下载到临时目录，核对通过后替换，不写任何版本记录
public sealed class ResourceRepairService(
    IGameInstallStore installs,
    IResourceIndexSource indexSource,
    IResourceManifestSource manifests,
    FileDownloader downloader,
    IGameProcessMonitor game,
    IOfficialLauncherMonitor launcher) : IResourceRepairService
{
    public ResourceJob CreateJob() =>
        new(ResourceOperation.Repair, installs.Get() is { } info ? InstalledPacks.LowestOf(info.Bundles) : null, RunAsync);

    private async Task RunAsync(ResourceTaskContext context, CancellationToken token)
    {
        context.SetStage(ResourceStage.Preparing);
        installs.Sync();
        var info = installs.Get() ?? throw new ResourceTaskException(ResourceError.GameNotFound);
        if (InstalledPacks.LowestOf(info.Bundles) is not { } version)
        {
            throw new ResourceTaskException(ResourceError.VersionMismatch);
        }

        var directory = info.Directory;
        ResourceGuards.EnsureNotRunning(game, launcher, directory);

        var index = await indexSource.GetAsync(token) ?? throw new ResourceTaskException(ResourceError.Network);
        var installed = InstalledPacks.Resolve(index.Current, info.Bundles)
            ?? throw new ResourceTaskException(ResourceError.VersionMismatch);
        if (installed.Packs.FirstOrDefault(p => !string.Equals(p.Version, installed.LocalVersionOf(p), StringComparison.OrdinalIgnoreCase)) is { } newer)
        {
            // 清单已是别的版本（一般是有新版本），旧版本无法按清单修复
            throw new ResourceTaskException(ResourceError.VersionMismatch, newer.Version);
        }

        var entries = await ResourceGuards.ManifestEntriesAsync(manifests, index, installed.Packs, token);
        context.AffectedFiles = await GameFileSync.RunAsync(
            entries,
            directory,
            DownloadDirectory.ForVersion(directory, version),
            index.CdnUrls,
            downloader,
            context,
            () => ResourceGuards.EnsureNotRunning(game, launcher, directory),
            token);

        DownloadDirectory.RemoveVersion(directory, version);
    }
}

public static class ResourceGuards
{
    public static void EnsureNotRunning(IGameProcessMonitor game, IOfficialLauncherMonitor launcher, string directory)
    {
        if (game.IsRunning())
        {
            throw new ResourceTaskException(ResourceError.GameRunning);
        }

        if (launcher.IsRunning(directory))
        {
            throw new ResourceTaskException(ResourceError.LauncherRunning);
        }
    }

    // 各资源包清单里的文件，去掉白名单和重复的
    public static async Task<List<SyncEntry>> ManifestEntriesAsync(
        IResourceManifestSource manifests,
        LauncherIndex index,
        IEnumerable<ResourcePack> packs,
        CancellationToken token)
    {
        var entries = new List<SyncEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pack in packs)
        {
            var files = await manifests.GetFilesAsync(index.CdnUrls, pack.IndexFile, pack.IndexFileMd5, token);
            entries.AddRange(files
                .Where(f => !ResourceWhitelist.IsSkipped(f.Dest, index.CheckWhitelist) && seen.Add(f.Dest))
                .Select(f => new SyncEntry(pack.BaseUrl, f)));
        }

        return entries;
    }
}
