namespace Xiyin.Core.Resource;

// 一个要和清单保持一致的文件，以及它的下载目录
public sealed record SyncEntry(string BaseUrl, ResourceFile File);

// 按清单核对游戏文件：坏的下载到临时目录，核对通过后替换，再复核替换过的文件
public static class GameFileSync
{
    // 返回有问题的文件数；ensureCanReplace 在下载前和替换前各调用一次
    public static async Task<int> RunAsync(
        IReadOnlyList<SyncEntry> entries,
        string gameDirectory,
        string staging,
        IReadOnlyList<string> cdns,
        FileDownloader downloader,
        ResourceTaskContext context,
        Action ensureCanReplace,
        CancellationToken token)
    {
        context.SetStage(ResourceStage.Verifying, entries.Sum(e => e.File.Size));
        var broken = new List<SyncEntry>();
        foreach (var entry in entries)
        {
            if (!await GameFileVerifier.IsIntactAsync(entry.File, GamePath(gameDirectory, entry), context.Transfer, token))
            {
                broken.Add(entry);
            }
        }

        if (broken.Count == 0)
        {
            return 0;
        }

        if (cdns.Count == 0)
        {
            throw new ResourceTaskException(ResourceError.Network);
        }

        ensureCanReplace();

        // 接着上次下载：先核对临时目录里已有的部分，下载进度从已有的字节开始
        var files = broken.Select(e => e.File).ToList();
        var resume = new DownloadResume();
        var partial = FileDownloader.PartialBytes(files, staging);
        if (partial > 0)
        {
            context.SetStage(ResourceStage.Inspecting, partial);
        }

        var existing = await downloader.InspectAsync(files, staging, resume, context.Transfer, token);
        context.SetStage(ResourceStage.Downloading, broken.Sum(e => e.File.Size));
        context.Transfer.AddExisting(existing);
        foreach (var entry in broken)
        {
            SeedChunkedFile(entry, gameDirectory, staging);
        }

        var pool = new CdnPool(cdns);
        foreach (var group in broken.GroupBy(e => e.BaseUrl))
        {
            await downloader.DownloadAllAsync(
                group.Select(e => e.File).ToList(), group.Key, pool, staging, context.Transfer, token, resume: resume);
        }

        // 替换很快，开始后不再响应暂停
        ensureCanReplace();
        context.SetStage(ResourceStage.Replacing, broken.Sum(e => e.File.Size));
        foreach (var entry in broken)
        {
            MoveInto(ResourcePaths.Resolve(staging, entry.File.Dest), GamePath(gameDirectory, entry));
            context.Transfer.AddExisting(entry.File.Size);
        }

        context.SetStage(ResourceStage.Verifying, broken.Sum(e => e.File.Size));
        foreach (var entry in broken)
        {
            if (!await GameFileVerifier.IsIntactAsync(entry.File, GamePath(gameDirectory, entry), context.Transfer, CancellationToken.None))
            {
                throw new ResourceTaskException(ResourceError.VerifyFailed, entry.File.Dest);
            }
        }

        return broken.Count;
    }

    public static void MoveInto(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(source, target, overwrite: true);
    }

    private static string GamePath(string directory, SyncEntry entry) => ResourcePaths.Resolve(directory, entry.File.Dest);

    // 大小没变的分块文件：先复制到临时目录作为续传起点，下载时只补坏掉的块
    private static void SeedChunkedFile(SyncEntry entry, string directory, string staging)
    {
        var source = GamePath(directory, entry);
        var target = ResourcePaths.Resolve(staging, entry.File.Dest);
        var part = target + FileDownloader.PartSuffix;
        if (entry.File.Chunks.Count == 0
            || File.Exists(target)
            || File.Exists(part)
            || !File.Exists(source)
            || new FileInfo(source).Length != entry.File.Size)
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(part)!);
        File.Copy(source, part);
    }
}
