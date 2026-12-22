using Xiyin.Core.Logging;

namespace Xiyin.Core.Resource;

// 一组补丁的位置；Number、Count 只用于日志
internal sealed record PatchGroupWork(
    string Pack,
    string BaseUrl,
    string GameDirectory,
    string PatchFolder,
    string ApplyFolder,
    string RedownloadFolder,
    PatchGroup Group,
    int Number,
    int Count);

// 一组补丁装进游戏目录：合成并核对结果；合成失败改为下载完整的新文件
// 合成失败记进进度记录，继续时不再合成，直接下载并接着已下载的部分
internal sealed class PatchGroupInstaller(IPatchApplier applier, FileDownloader downloader, TimeProvider time)
{
    public async Task InstallAsync(
        PatchGroupWork work, UpdateJournal journal, CdnPool cdns, ResourceTaskContext context, CancellationToken token)
    {
        var group = work.Group;
        var fallbackKey = UpdateJournal.FallbackKey(work.Pack, group.Diff);
        context.ChangeStage(ResourceStage.Patching);

        var source = work.ApplyFolder;
        var failure = journal.IsDone(fallbackKey) ? "上次合成失败" : await TryPatchAsync(work, context.Transfer, token);
        if (failure is not null)
        {
            journal.MarkDone(fallbackKey);
            Log.Warning("资源", $"{work.Pack} 第 {work.Number}/{work.Count} 组（{group.Diff}）合成失败：{failure}，"
                + $"改为下载 {group.Targets.Count} 个新文件，共 {ResourceText.Size(group.Targets.Sum(t => t.Size))}");
            context.ChangeStage(ResourceStage.Downloading);
            await downloader.DownloadAllAsync(group.Targets, work.BaseUrl, cdns, work.RedownloadFolder, context.Transfer, token);
            source = work.RedownloadFolder;
        }

        // 这一组放进游戏目录，之后不再响应暂停
        foreach (var target in group.Targets)
        {
            GameFileSync.MoveInto(ResourcePaths.Resolve(source, target.Dest), ResourcePaths.Resolve(work.GameDirectory, target.Dest));
        }

        journal.MarkDone(UpdateJournal.GroupKey(work.Pack, group.Diff));
        SafeFile.TryDelete(ResourcePaths.Resolve(work.PatchFolder, group.Diff));
    }

    // 成功返回 null；失败返回原因，并撤回这一组合成时计入的进度
    private async Task<string?> TryPatchAsync(PatchGroupWork work, TransferProgress transfer, CancellationToken token)
    {
        var progress = new GroupProgress(transfer, work.Group.Targets.Sum(t => t.Size));
        SafeFile.ResetFolder(work.ApplyFolder);
        var failure = await PatchAndVerifyAsync(work, progress.Add, token);
        if (failure is null)
        {
            progress.Complete();
        }
        else
        {
            progress.Rollback();
        }

        return failure;
    }

    private async Task<string?> PatchAndVerifyAsync(PatchGroupWork work, Action<long> onWritten, CancellationToken token)
    {
        var diffPath = ResourcePaths.Resolve(work.PatchFolder, work.Group.Diff);
        if (!File.Exists(diffPath))
        {
            return "补丁文件不存在";
        }

        try
        {
            await applier.ApplyAsync(work.GameDirectory, diffPath, work.ApplyFolder, onWritten, token);
        }
        catch (Exception e) when (!token.IsCancellationRequested)
        {
            return $"合成出错 {e.GetType().Name} {e.Message}";
        }

        var ignored = new TransferProgress(0, time);
        foreach (var target in work.Group.Targets)
        {
            if (!await GameFileVerifier.IsIntactAsync(target, ResourcePaths.Resolve(work.ApplyFolder, target.Dest), ignored, token))
            {
                return $"结果核对不通过 {target.Dest}";
            }
        }

        return null;
    }

    // 一组的进度：合成时边写边计，成功时补齐到这一组的大小，失败时全部撤回
    private sealed class GroupProgress(TransferProgress transfer, long size)
    {
        private long _written;

        public void Add(long bytes)
        {
            Interlocked.Add(ref _written, bytes);
            transfer.AddDownloaded(bytes);
        }

        public void Complete() => transfer.AddExisting(size - Interlocked.Read(ref _written));

        public void Rollback() => transfer.AddDownloaded(-Interlocked.Read(ref _written));
    }
}
