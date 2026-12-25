using Xiyin.Core.Game;
using Xiyin.Core.Logging;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Resource;

// 删除一个包体：只删其他包体都不用的文件，至少保留一个包体；界面在后台线程调用
public sealed class BundleRemover(
    IGameInstallStore installs,
    ISettingStore settings,
    IResourceIndexSource indexSource,
    IResourceManifestSource manifests,
    IGameProcessMonitor game,
    IOfficialLauncherMonitor launcher,
    DataPaths paths,
    TimeProvider time)
{
    // 不能删时抛出 ResourceTaskException，这时还没有改动任何文件
    public async Task<UninstallResult> RemoveAsync(string bundle, CancellationToken cancellationToken = default)
    {
        var directory = installs.Get()?.Directory ?? throw new ResourceTaskException(ResourceError.GameNotFound);
        ResourceGuards.EnsureNotRunning(game, launcher, directory);

        var index = await indexSource.GetAsync(cancellationToken) ?? throw new ResourceTaskException(ResourceError.Network);
        var release = index.Current;
        var existing = ResourceBundles.ReadFromGame(directory).Where(b => b.Version is not null).ToList();
        EnsureCanRemove(release, bundle, existing);

        var exclusive = GameInstallPlanner.ExclusivePacks(release, bundle, existing)!;
        var kept = existing.Where(b => !b.Name.Equals(bundle, StringComparison.OrdinalIgnoreCase)).Select(b => b.Name);
        var keptPacks = GameInstallPlanner.PacksToDownload(release, kept, [])!;

        // 安装时白名单里的文件也下载了，这里一起算
        var full = index with { CheckWhitelist = [] };
        var keptFiles = (await ResourceGuards.ManifestEntriesAsync(manifests, full, keptPacks, cancellationToken)).Select(e => e.File).ToList();
        var ownFiles = await ResourceGuards.ManifestEntriesAsync(manifests, full, exclusive, cancellationToken);
        var keep = keptFiles.Select(f => ResourcePaths.Resolve(directory, f.Dest)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var delete = ownFiles
            .Select(e => ResourcePaths.Resolve(directory, e.File.Dest))
            .Where(path => !keep.Contains(path) && File.Exists(path))
            .ToList();

        // 先改记录再删：中途断电只会留下没用的文件，不会记着装了、文件却不全
        ResourceGuards.EnsureNotRunning(game, launcher, directory);
        OfficialRecords.Remove(
            directory, bundle, exclusive.Select(p => p.Name), keptFiles, paths.OfficialRecordBackupDirectory, time.GetLocalNow());
        installs.Reimport();
        if (bundle.Equals(settings.Get(SettingKeys.LaunchBundle), StringComparison.OrdinalIgnoreCase))
        {
            settings.Set(SettingKeys.LaunchBundle, "");
        }

        var result = GameUninstaller.DeleteFiles(delete);
        RemoveEmptyParents(directory, delete);
        Log.Info("资源", $"已删除包体 {bundle}：{delete.Count - result.FailedFiles} 个文件，释放 {ResourceText.Size(result.FreedBytes)}，{result.FailedFiles} 个没能删除");
        return result;
    }

    // 已安装、不是最后一个，而且所有包体都是清单的版本
    private static void EnsureCanRemove(ResourceRelease release, string bundle, List<ResourceBundle> existing)
    {
        if (existing.Count < 2
            || !existing.Any(b => b.Name.Equals(bundle, StringComparison.OrdinalIgnoreCase))
            || InstalledPacks.Resolve(release, existing) is not { } installed)
        {
            throw new ResourceTaskException(ResourceError.VersionMismatch);
        }

        if (installed.Packs.FirstOrDefault(p => !string.Equals(p.Version, installed.LocalVersionOf(p), StringComparison.OrdinalIgnoreCase)) is { } newer)
        {
            throw new ResourceTaskException(ResourceError.VersionMismatch, newer.Version);
        }
    }

    // 删空了的文件夹一层层往上删，到游戏目录为止
    private static void RemoveEmptyParents(string directory, IEnumerable<string> files)
    {
        foreach (var start in files.Select(Path.GetDirectoryName).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                for (var folder = start;
                     !InstallTarget.SamePath(folder, directory) && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any();
                     folder = Path.GetDirectoryName(folder)!)
                {
                    Directory.Delete(folder);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
