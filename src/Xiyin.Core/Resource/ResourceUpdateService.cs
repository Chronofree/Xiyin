using Xiyin.Core.Game;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Resource;

public interface IResourceUpdateService
{
    // 交给 IResourceTaskRunner 执行；targetVersion 只用于显示
    ResourceJob CreateUpdateJob(string? targetVersion = null);

    ResourceJob CreatePredownloadJob(string? targetVersion = null);
}

// 游戏更新：下载补丁 → 逐组合成、核对、放进游戏目录 → 删除旧文件 → 写版本记录
// 预下载：只下载补丁，不动游戏文件
// 已安装的包体一起处理，共用的资源包只处理一次
// 精简模式跳过清单标记的资源；界面刚选的模式优先，继续或预下载后更新时沿用进度记录里的模式
public sealed class ResourceUpdateService(
    IGameInstallStore installs,
    IResourceIndexSource indexSource,
    IResourceManifestSource manifests,
    FileDownloader downloader,
    IPatchApplier applier,
    IGameProcessMonitor game,
    IOfficialLauncherMonitor launcher,
    DataPaths paths,
    TimeProvider time,
    Func<string, long>? freeSpace = null,
    IResourceModeRequests? modes = null) : IResourceUpdateService
{
    private const string ApplyFolder = "apply";
    private const string FullFolder = "full";

    private readonly Func<string, long> _freeSpace = freeSpace ?? FreeSpaceOf;

    private sealed record PackWork(ResourcePack Pack, ResourcePatch? Patch, PatchManifest? Manifest);

    // Local：已安装包体里最低的版本，进度记录按它区分
    private sealed record Plan(
        GameInstallInfo Info,
        InstalledPacks Installed,
        string Local,
        string Target,
        LauncherIndex Index,
        List<PackWork> Work);

    public ResourceJob CreateUpdateJob(string? targetVersion = null) =>
        new(ResourceOperation.Update, targetVersion, (context, token) => RunAsync(context, token, predownload: false));

    public ResourceJob CreatePredownloadJob(string? targetVersion = null) =>
        new(ResourceOperation.Predownload, targetVersion, (context, token) => RunAsync(context, token, predownload: true));

    private async Task RunAsync(ResourceTaskContext context, CancellationToken token, bool predownload)
    {
        context.SetStage(ResourceStage.Preparing);
        if (await PlanAsync(predownload, token) is not { } plan)
        {
            return;
        }

        var directory = plan.Info.Directory;
        var staging = DownloadDirectory.ForVersion(directory, plan.Target);
        DownloadDirectory.RemoveOthers(directory, plan.Target);
        var journal = UpdateJournal.Load(staging, plan.Local);
        var mode = ResolveMode(journal, plan.Target);

        var downloads = plan.Work
            .Where(w => w.Manifest is not null)
            .SelectMany(w => PendingDownloads(w, journal, mode).Select(f => (Work: w, File: f)))
            .ToList();
        EnsureSpace(plan, journal, staging, downloads.Select(d => (d.Work, d.File)), predownload, mode);

        var groups = downloads
            .GroupBy(d => (d.Work.Pack.Name, Base: d.File.FromFolder ?? d.Work.Patch!.BaseUrl))
            .Select(g => (g.Key.Base, Root: PatchFolder(staging, g.Key.Name), Files: g.Select(d => d.File.File).ToList()))
            .ToList();

        // 续传：先核对已下载的部分，下载进度从已有的字节开始
        var resume = new DownloadResume();
        var partial = groups.Sum(g => FileDownloader.PartialBytes(g.Files, g.Root));
        if (partial > 0)
        {
            context.SetStage(ResourceStage.Inspecting, partial);
        }

        long existing = 0;
        foreach (var group in groups)
        {
            existing += await downloader.InspectAsync(group.Files, group.Root, resume, context.Transfer, token);
        }

        context.SetStage(ResourceStage.Downloading, groups.Sum(g => g.Files.Sum(f => f.Size)));
        context.Transfer.AddExisting(existing);
        var cdns = new CdnPool(plan.Index.CdnUrls);
        foreach (var group in groups)
        {
            await downloader.DownloadAllAsync(group.Files, group.Base, cdns, group.Root, context.Transfer, token, resume: resume);
        }

        if (predownload)
        {
            foreach (var work in plan.Work)
            {
                journal.MarkDone("predownload/" + work.Pack.Name);
            }

            return;
        }

        foreach (var work in plan.Work)
        {
            if (work.Manifest is { } manifest)
            {
                await ApplyPatchAsync(plan, work, manifest, mode, staging, journal, cdns, context, token);
            }
            else
            {
                await SyncFullPackAsync(plan, work, staging, journal, context, token);
            }
        }

        context.SetStage(ResourceStage.Recording);
        var files = (await ResourceGuards.ManifestEntriesAsync(
                manifests, plan.Index with { CheckWhitelist = [] }, plan.Installed.Packs, token))
            .Select(e => e.File)
            .ToList();
        OfficialRecords.Write(
            directory,
            plan.Installed.PackNamesByBundle(),
            plan.Target,
            files,
            paths.OfficialRecordBackupDirectory,
            time.GetLocalNow());
        installs.Reimport();
        DownloadDirectory.RemoveVersion(directory, plan.Target);
    }

    private async Task<Plan?> PlanAsync(bool predownload, CancellationToken token)
    {
        var info = installs.Get() ?? throw new ResourceTaskException(ResourceError.GameNotFound);
        if (InstalledPacks.LowestOf(info.Bundles) is null)
        {
            throw new ResourceTaskException(ResourceError.VersionMismatch);
        }

        // 预下载不动游戏文件，游戏运行时也可以进行
        if (!predownload)
        {
            ResourceGuards.EnsureNotRunning(game, launcher, info.Directory);
        }

        var index = await indexSource.GetAsync(token) ?? throw new ResourceTaskException(ResourceError.Network);
        var release = predownload ? index.Predownload : index.Current;
        var installed = (release is null ? null : InstalledPacks.Resolve(release, info.Bundles))
            ?? throw new ResourceTaskException(ResourceError.VersionMismatch);
        var todo = installed.Outdated().ToList();
        if (todo.Count == 0)
        {
            return null;
        }

        if (index.CdnUrls.Count == 0)
        {
            throw new ResourceTaskException(ResourceError.Network);
        }

        var work = new List<PackWork>();
        foreach (var pack in todo)
        {
            if (pack.PatchFrom(installed.LocalVersionOf(pack)) is { } patch)
            {
                work.Add(new PackWork(pack, patch, await manifests.GetPatchAsync(index.CdnUrls, patch.IndexFile, patch.IndexFileMd5, token)));
            }
            else if (!predownload)
            {
                work.Add(new PackWork(pack, null, null));
            }
        }

        return new Plan(info, installed, installed.LowestVersion, todo[0].Version, index, work);
    }

    private ResourceMode ResolveMode(UpdateJournal journal, string target)
    {
        if (modes?.Take(target) is { } requested)
        {
            journal.SetMode(requested);
            return requested;
        }

        return journal.Mode ?? ResourceMode.Full;
    }

    // 已合成的组不再下载补丁，已放好的整个替换的文件不再下载
    private static IEnumerable<PatchFile> PendingDownloads(PackWork work, UpdateJournal journal, ResourceMode mode)
    {
        var manifest = work.Manifest!;
        var diffs = manifest.GroupsFor(mode)
            .Where(g => !journal.IsDone(GroupKey(work, g)))
            .Select(g => g.Diff)
            .ToHashSet(StringComparer.Ordinal);
        HashSet<PatchFile> whole = journal.IsDone(FilesKey(work))
            ? []
            : manifest.WholeFilesFor(mode).ToHashSet();
        return manifest.Files.Where(f => diffs.Contains(f.File.Dest) || whole.Contains(f));
    }

    // 需要的空间 = 还没下载的补丁 + 合成时最大的一组（逐组合成、放好后再做下一组）
    private void EnsureSpace(
        Plan plan,
        UpdateJournal journal,
        string staging,
        IEnumerable<(PackWork Work, PatchFile File)> downloads,
        bool predownload,
        ResourceMode mode)
    {
        long need = 0;
        foreach (var (work, file) in downloads)
        {
            var path = ResourcePaths.Resolve(PatchFolder(staging, work.Pack.Name), file.File.Dest);
            if (!(File.Exists(path) && new FileInfo(path).Length == file.File.Size))
            {
                need += file.File.Size;
            }
        }

        if (!predownload)
        {
            long apply = 0;
            foreach (var work in plan.Work)
            {
                apply = Math.Max(apply, work.Manifest is { } manifest
                    ? manifest.GroupsFor(mode).Where(g => !journal.IsDone(GroupKey(work, g))).Select(g => g.Targets.Sum(t => t.Size)).DefaultIfEmpty().Max()
                    : work.Pack.Size);
            }

            need += apply;
        }

        if (_freeSpace(plan.Info.Directory) < need)
        {
            throw new ResourceTaskException(ResourceError.DiskFull, need.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    private async Task ApplyPatchAsync(
        Plan plan,
        PackWork work,
        PatchManifest manifest,
        ResourceMode mode,
        string staging,
        UpdateJournal journal,
        CdnPool cdns,
        ResourceTaskContext context,
        CancellationToken token)
    {
        var directory = plan.Info.Directory;
        var patchFolder = PatchFolder(staging, work.Pack.Name);
        var output = Path.Combine(staging, ApplyFolder);
        var groups = manifest.GroupsFor(mode).Where(g => !journal.IsDone(GroupKey(work, g))).ToList();

        ResourceGuards.EnsureNotRunning(game, launcher, directory);
        context.SetStage(ResourceStage.Patching, groups.Sum(g => g.Targets.Sum(t => t.Size)));
        foreach (var group in groups)
        {
            var size = group.Targets.Sum(t => t.Size);
            long written = 0;
            ResetFolder(output);

            var diffPath = ResourcePaths.Resolve(patchFolder, group.Diff);
            var patched = await TryApplyAsync(directory, diffPath, output, group, bytes =>
            {
                Interlocked.Add(ref written, bytes);
                context.Transfer.AddDownloaded(bytes);
            }, token);

            if (!patched)
            {
                // 合成失败或结果不对：这一组的新文件整个下载
                ResetFolder(output);
                await downloader.DownloadAllAsync(
                    group.Targets, work.Pack.BaseUrl, cdns, output, new TransferProgress(size, time), token);
            }

            context.Transfer.AddDownloaded(size - Interlocked.Read(ref written));

            // 这一组放进游戏目录，之后不再响应暂停
            foreach (var target in group.Targets)
            {
                GameFileSync.MoveInto(ResourcePaths.Resolve(output, target.Dest), ResourcePaths.Resolve(directory, target.Dest));
            }

            journal.MarkDone(GroupKey(work, group));
            TryDeleteFile(diffPath);
        }

        TryDeleteFolder(output);

        if (!journal.IsDone(FilesKey(work)))
        {
            var whole = manifest.WholeFilesFor(mode).ToList();
            context.SetStage(ResourceStage.Replacing, whole.Sum(f => f.File.Size));
            foreach (var file in whole)
            {
                var source = ResourcePaths.Resolve(patchFolder, file.File.Dest);
                if (File.Exists(source))
                {
                    GameFileSync.MoveInto(source, ResourcePaths.Resolve(directory, file.File.Dest));
                }

                context.Transfer.AddExisting(file.File.Size);
            }

            journal.MarkDone(FilesKey(work));
        }

        if (!journal.IsDone(DeleteKey(work)))
        {
            // 新版本还要用的路径不删
            var keep = manifest.Groups.SelectMany(g => g.Targets).Select(t => t.Dest)
                .Concat(manifest.WholeFiles.Select(f => f.File.Dest))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var dest in manifest.DeleteFiles.Where(d => !keep.Contains(d)))
            {
                TryDeleteFile(ResourcePaths.Resolve(directory, dest));
            }

            journal.MarkDone(DeleteKey(work));
        }
    }

    private async Task<bool> TryApplyAsync(
        string directory, string diffPath, string output, PatchGroup group, Action<long> onWritten, CancellationToken token)
    {
        if (!File.Exists(diffPath))
        {
            return false;
        }

        try
        {
            await applier.ApplyAsync(directory, diffPath, output, onWritten, token);
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            return false;
        }

        var ignored = new TransferProgress(0, time);
        foreach (var target in group.Targets)
        {
            if (!await GameFileVerifier.IsIntactAsync(target, ResourcePaths.Resolve(output, target.Dest), ignored, token))
            {
                return false;
            }
        }

        return true;
    }

    // 没有对应补丁：按新版本清单核对，下载不同的文件
    private async Task SyncFullPackAsync(
        Plan plan, PackWork work, string staging, UpdateJournal journal, ResourceTaskContext context, CancellationToken token)
    {
        var key = work.Pack.Name + "/full";
        if (journal.IsDone(key))
        {
            return;
        }

        var directory = plan.Info.Directory;
        var entries = await ResourceGuards.ManifestEntriesAsync(manifests, plan.Index, [work.Pack], token);
        await GameFileSync.RunAsync(
            entries,
            directory,
            Path.Combine(staging, FullFolder),
            plan.Index.CdnUrls,
            downloader,
            context,
            () => ResourceGuards.EnsureNotRunning(game, launcher, directory),
            token);
        journal.MarkDone(key);
    }

    private static string PatchFolder(string staging, string pack) => Path.Combine(staging, "patch", pack);

    private static string GroupKey(PackWork work, PatchGroup group) => $"{work.Pack.Name}/group/{group.Diff}";

    private static string FilesKey(PackWork work) => work.Pack.Name + "/files";

    private static string DeleteKey(PackWork work) => work.Pack.Name + "/delete";

    private static long FreeSpaceOf(string directory) =>
        new DriveInfo(Path.GetPathRoot(Path.GetFullPath(directory))!).AvailableFreeSpace;

    private static void ResetFolder(string folder)
    {
        TryDeleteFolder(folder);
        Directory.CreateDirectory(folder);
    }

    private static void TryDeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
