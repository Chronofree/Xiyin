using Xiyin.Core.Game;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Resource;

public interface IGameInstallService
{
    // 按保存的安装请求执行，交给 IResourceTaskRunner
    ResourceJob CreateJob();
}

// 安装游戏、追加包体：只下载还没有的资源包 → 核对后放进游戏目录 → 写官方版本记录 → 设为游戏目录
public sealed class GameInstallService(
    IGameInstallRequests requests,
    IGameInstallStore installs,
    ISettingStore settings,
    IResourceIndexSource indexSource,
    IResourceManifestSource manifests,
    FileDownloader downloader,
    IGameProcessMonitor game,
    IOfficialLauncherMonitor launcher,
    DataPaths paths,
    TimeProvider time,
    Func<string, long?>? freeSpace = null) : IGameInstallService
{
    private readonly Func<string, long?> _freeSpace = freeSpace ?? DiskSpace.FreeBytes;

    public ResourceJob CreateJob() => new(ResourceOperation.Install, null, RunAsync);

    private async Task RunAsync(ResourceTaskContext context, CancellationToken token)
    {
        context.SetStage(ResourceStage.Preparing);
        var request = requests.Get() ?? throw new ResourceTaskException(ResourceError.GameNotFound);
        var directory = Path.GetFullPath(request.Directory);
        var index = await indexSource.GetAsync(token) ?? throw new ResourceTaskException(ResourceError.Network);
        var release = index.Current;

        // 目录里已有游戏时是追加包体：已有的必须是清单的版本
        List<ResourceBundle> existing = GameDirectory.IsValid(directory)
            ? ResourceBundles.ReadFromGame(directory).Where(b => b.Version is not null).ToList()
            : new List<ResourceBundle>();
        if (existing.Count > 0)
        {
            var installed = InstalledPacks.Resolve(release, existing)
                ?? throw new ResourceTaskException(ResourceError.VersionMismatch);
            if (installed.Packs.FirstOrDefault(p => !string.Equals(p.Version, installed.LocalVersionOf(p), StringComparison.OrdinalIgnoreCase)) is { } newer)
            {
                throw new ResourceTaskException(ResourceError.VersionMismatch, newer.Version);
            }

            ResourceGuards.EnsureNotRunning(game, launcher, directory);
        }

        var bundles = existing.Select(b => b.Name)
            .Concat(request.Bundles)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var allPacks = GameInstallPlanner.PacksToDownload(release, bundles, [])
            ?? throw new ResourceTaskException(ResourceError.VersionMismatch);
        var newPacks = GameInstallPlanner.PacksToDownload(release, request.Bundles, existing)!;
        var version = allPacks[0].Version;

        // 安装时白名单里的文件也要下载
        var full = index with { CheckWhitelist = [] };
        var entries = await ResourceGuards.ManifestEntriesAsync(manifests, full, newPacks, token);
        EnsureSpace(directory, entries);

        Directory.CreateDirectory(directory);
        context.AffectedFiles = await GameFileSync.RunAsync(
            entries,
            directory,
            DownloadDirectory.ForVersion(directory, version),
            index.CdnUrls,
            downloader,
            context,
            () =>
            {
                if (existing.Count > 0)
                {
                    ResourceGuards.EnsureNotRunning(game, launcher, directory);
                }
            },
            token);

        context.SetStage(ResourceStage.Recording);
        var files = (await ResourceGuards.ManifestEntriesAsync(manifests, full, allPacks, token)).Select(e => e.File).ToList();
        OfficialRecords.Write(
            directory,
            bundles.ToDictionary(
                b => b,
                b => (IReadOnlyList<string>)release.PacksOf(b)!.Select(p => p.Name).ToList(),
                StringComparer.OrdinalIgnoreCase),
            version,
            files,
            paths.OfficialRecordBackupDirectory,
            time.GetLocalNow());

        settings.Set(SettingKeys.GameDirectory, directory);
        installs.Reimport();
        requests.Clear();
        DownloadDirectory.RemoveVersion(directory, version);
    }

    // 已经在游戏目录里、大小对的文件不算（接着装时）
    private void EnsureSpace(string directory, IEnumerable<SyncEntry> entries)
    {
        long need = 0;
        foreach (var entry in entries)
        {
            var path = ResourcePaths.Resolve(directory, entry.File.Dest);
            if (!(File.Exists(path) && new FileInfo(path).Length == entry.File.Size))
            {
                need += entry.File.Size;
            }
        }

        if (_freeSpace(directory) is { } free && free < need)
        {
            throw new ResourceTaskException(ResourceError.DiskFull, need.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
