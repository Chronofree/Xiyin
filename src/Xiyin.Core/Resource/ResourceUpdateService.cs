using Xiyin.Core.Game;
using Xiyin.Core.Logging;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Resource;

public interface IResourceUpdateService
{
    // 交给 IResourceTaskRunner 执行；targetVersion 只用于显示
    ResourceJob CreateUpdateJob(string? targetVersion = null);

    ResourceJob CreatePredownloadJob(string? targetVersion = null);
}

// 游戏更新：核对已下载的补丁 → 下载补丁 → 逐组合成、放进游戏目录 → 整个替换的文件 → 删除旧文件 → 写版本记录
// 预下载：只下载补丁，不动游戏文件
// 已安装的包体一起处理，共用的资源包只处理一次
// 精简模式跳过清单标记的资源；界面刚选的模式优先，继续或预下载后更新时沿用进度记录里的，都没有时沿用上一次的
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
    private const string RedownloadFolder = "redownload";

    private readonly Func<string, long> _freeSpace = freeSpace ?? FreeSpaceOf;

    private sealed record PackWork(ResourcePack Pack, ResourcePatch? Patch, PatchManifest? Manifest)
    {
        public string Name => Pack.Name;
    }

    // Local：已安装包体里最低的版本，进度记录按它区分
    private sealed record Plan(
        GameInstallInfo Info,
        InstalledPacks Installed,
        string Local,
        string Target,
        LauncherIndex Index,
        List<PackWork> Work);

    // 同一个包、同一个下载地址的一批补丁文件
    private sealed record DownloadBatch(string Pack, string BaseUrl, string Root, List<ResourceFile> Files);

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

        var cdns = new CdnPool(plan.Index.CdnUrls);
        await DownloadPatchesAsync(plan, staging, journal, mode, predownload, cdns, context, token);
        if (predownload)
        {
            journal.MarkDone(plan.Work.Select(w => UpdateJournal.PredownloadKey(w.Name)));
            return;
        }

        // 合成和替换共用一个进度，已完成的部分直接计入；没有补丁的包之后按清单核对
        var patchWorks = plan.Work.Where(w => w.Manifest is not null).ToList();
        var applyTotal = patchWorks.Sum(w => ApplyBytes(w, mode));
        if (applyTotal > 0)
        {
            context.SetStage(ResourceStage.Patching, applyTotal, patchWorks.Sum(w => AppliedBytes(w, journal, mode)));
        }

        var installer = new PatchGroupInstaller(applier, downloader, time);
        foreach (var work in patchWorks)
        {
            await ApplyPatchAsync(plan, work, work.Manifest!, mode, staging, journal, installer, cdns, context, token);
        }

        foreach (var work in plan.Work.Where(w => w.Manifest is null))
        {
            await SyncFullPackAsync(plan, work, staging, journal, context, token);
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

    // 核对已下载的部分 → 下载还缺的补丁；下载好的记进进度记录，之后不再核对
    private async Task DownloadPatchesAsync(
        Plan plan,
        string staging,
        UpdateJournal journal,
        ResourceMode mode,
        bool predownload,
        CdnPool cdns,
        ResourceTaskContext context,
        CancellationToken token)
    {
        var downloads = plan.Work
            .Where(w => w.Manifest is not null)
            .SelectMany(w => PendingDownloads(w, journal, mode).Select(f => (Work: w, File: f)))
            .ToList();
        var batches = downloads
            .GroupBy(d => (d.Work.Name, Base: d.File.FromFolder ?? d.Work.Patch!.BaseUrl))
            .Select(g => new DownloadBatch(g.Key.Name, g.Key.Base, PatchFolder(staging, g.Key.Name), g.Select(d => d.File.File).ToList()))
            .ToList();

        var toCheck = batches
            .SelectMany(b => b.Files.Select(f => new PatchCheckItem(b.Pack, f, ResourcePaths.Resolve(b.Root, f.Dest))))
            .Where(item => PatchFileCheck.Needs(item, journal))
            .ToList();
        var partial = batches.Sum(b => FileDownloader.PartialBytes(b.Files, b.Root));
        var inspect = partial + toCheck.Sum(item => item.Entry.Size);
        if (inspect > 0)
        {
            context.SetStage(ResourceStage.Inspecting, inspect);
        }

        await PatchFileCheck.RunAsync(toCheck, journal, context.Transfer, token);
        EnsureSpace(plan, journal, staging, downloads, predownload, mode);

        var resume = new DownloadResume();
        long existing = 0;
        foreach (var batch in batches)
        {
            existing += await downloader.InspectAsync(batch.Files, batch.Root, resume, context.Transfer, token);
        }

        var total = batches.Sum(b => b.Files.Sum(f => f.Size));
        Log.Info("资源", $"{(predownload ? "预下载" : "更新")} {plan.Local} → {plan.Target}，{mode} 模式，"
            + $"补丁 {downloads.Count} 个共 {ResourceText.Size(total)}，本地已有 {ResourceText.Size(existing)}，"
            + $"待合成 {plan.Work.Sum(w => PendingGroups(w, journal, mode).Count())} 组，整包核对 {plan.Work.Count(w => w.Manifest is null)} 个包");

        context.SetStage(ResourceStage.Downloading, total, existing);
        foreach (var batch in batches)
        {
            await downloader.DownloadAllAsync(batch.Files, batch.BaseUrl, cdns, batch.Root, context.Transfer, token, resume: resume);
            journal.MarkDone(batch.Files.Select(f => UpdateJournal.VerifiedKey(batch.Pack, f)));
        }
    }

    private async Task<Plan?> PlanAsync(bool predownload, CancellationToken token)
    {
        // 可能刚用别的启动器更新过，按旧版本打补丁会出错
        installs.Sync();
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

        var index = await indexSource.GetAsync(token);
        if (index is null && indexSource.Last is { } last)
        {
            Log.Warning("资源", "读取清单失败，用之前读到的清单继续");
            index = last;
        }

        if (index is null)
        {
            throw new ResourceTaskException(ResourceError.Network);
        }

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
        var requested = modes?.Take(target);
        var mode = requested ?? journal.Mode ?? modes?.Last ?? ResourceMode.Full;
        if (requested is not null || mode != (journal.Mode ?? ResourceMode.Full))
        {
            journal.SetMode(mode);
        }

        modes?.Remember(mode);
        return mode;
    }

    private static IEnumerable<PatchGroup> PendingGroups(PackWork work, UpdateJournal journal, ResourceMode mode) =>
        work.Manifest?.GroupsFor(mode).Where(g => !journal.IsDone(UpdateJournal.GroupKey(work.Name, g.Diff))) ?? [];

    private static long GroupBytes(PatchGroup group) => group.Targets.Sum(t => t.Size);

    // 合成和替换阶段的总量
    private static long ApplyBytes(PackWork work, ResourceMode mode) =>
        work.Manifest!.GroupsFor(mode).Sum(GroupBytes) + work.Manifest.WholeFilesFor(mode).Sum(f => f.File.Size);

    // 上次已经放进游戏目录的部分
    private static long AppliedBytes(PackWork work, UpdateJournal journal, ResourceMode mode) =>
        ApplyBytes(work, mode)
        - PendingGroups(work, journal, mode).Sum(GroupBytes)
        - (journal.IsDone(UpdateJournal.FilesKey(work.Name)) ? 0 : work.Manifest!.WholeFilesFor(mode).Sum(f => f.File.Size));

    // 已合成的组和上次合成失败的组不再下载补丁，已放好的整个替换的文件不再下载
    private static IEnumerable<PatchFile> PendingDownloads(PackWork work, UpdateJournal journal, ResourceMode mode)
    {
        var manifest = work.Manifest!;
        var diffs = PendingGroups(work, journal, mode)
            .Where(g => !journal.IsDone(UpdateJournal.FallbackKey(work.Name, g.Diff)))
            .Select(g => g.Diff)
            .ToHashSet(StringComparer.Ordinal);
        HashSet<PatchFile> whole = journal.IsDone(UpdateJournal.FilesKey(work.Name))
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
            var path = ResourcePaths.Resolve(PatchFolder(staging, work.Name), file.File.Dest);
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
                apply = Math.Max(apply, work.Manifest is not null
                    ? PendingGroups(work, journal, mode).Select(GroupBytes).DefaultIfEmpty().Max()
                    : work.Pack.Size);
            }

            need += apply;
        }

        if (_freeSpace(plan.Info.Directory) < need)
        {
            throw new ResourceTaskException(ResourceError.DiskFull, need.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    // 逐组装进游戏目录 → 整个替换的文件 → 删除新版本不用的文件；每一步记进进度记录
    private async Task ApplyPatchAsync(
        Plan plan,
        PackWork work,
        PatchManifest manifest,
        ResourceMode mode,
        string staging,
        UpdateJournal journal,
        PatchGroupInstaller installer,
        CdnPool cdns,
        ResourceTaskContext context,
        CancellationToken token)
    {
        var directory = plan.Info.Directory;
        var patchFolder = PatchFolder(staging, work.Name);
        var output = Path.Combine(staging, ApplyFolder);
        var redownload = Path.Combine(staging, RedownloadFolder, work.Name);
        var groups = manifest.GroupsFor(mode).ToList();

        ResourceGuards.EnsureNotRunning(game, launcher, directory);
        for (var i = 0; i < groups.Count; i++)
        {
            if (!journal.IsDone(UpdateJournal.GroupKey(work.Name, groups[i].Diff)))
            {
                var group = new PatchGroupWork(work.Name, work.Pack.BaseUrl, directory, patchFolder, output, redownload, groups[i], i + 1, groups.Count);
                await installer.InstallAsync(group, journal, cdns, context, token);
            }
        }

        SafeFile.TryDeleteFolder(output);
        SafeFile.TryDeleteFolder(redownload);

        if (!journal.IsDone(UpdateJournal.FilesKey(work.Name)))
        {
            context.ChangeStage(ResourceStage.Replacing);
            foreach (var file in manifest.WholeFilesFor(mode))
            {
                var source = ResourcePaths.Resolve(patchFolder, file.File.Dest);
                if (File.Exists(source))
                {
                    GameFileSync.MoveInto(source, ResourcePaths.Resolve(directory, file.File.Dest));
                }

                context.Transfer.AddExisting(file.File.Size);
            }

            journal.MarkDone(UpdateJournal.FilesKey(work.Name));
        }

        if (!journal.IsDone(UpdateJournal.DeleteKey(work.Name)))
        {
            // 新版本还要用的路径不删
            var keep = manifest.Groups.SelectMany(g => g.Targets).Select(t => t.Dest)
                .Concat(manifest.WholeFiles.Select(f => f.File.Dest))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var dest in manifest.DeleteFiles.Where(d => !keep.Contains(d)))
            {
                SafeFile.TryDelete(ResourcePaths.Resolve(directory, dest));
            }

            journal.MarkDone(UpdateJournal.DeleteKey(work.Name));
        }
    }

    // 没有对应补丁：按新版本清单核对，下载不同的文件
    private async Task SyncFullPackAsync(
        Plan plan, PackWork work, string staging, UpdateJournal journal, ResourceTaskContext context, CancellationToken token)
    {
        var key = UpdateJournal.FullKey(work.Name);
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

    private static long FreeSpaceOf(string directory) =>
        new DriveInfo(Path.GetPathRoot(Path.GetFullPath(directory))!).AvailableFreeSpace;
}
