using Xiyin.Core.Logging;

namespace Xiyin.Core.Resource;

// FullPath：补丁在临时目录里的位置
internal sealed record PatchCheckItem(string Pack, ResourceFile Entry, string FullPath);

// 已下载的补丁按校验值核对：大小对但没核对过的，可能是以前的版本下载的，也可能是开服后官方换了同名补丁
internal static class PatchFileCheck
{
    public static bool Needs(PatchCheckItem item, UpdateJournal journal) =>
        item.Entry.Md5.Length > 0
        && !journal.IsDone(UpdateJournal.VerifiedKey(item.Pack, item.Entry))
        && File.Exists(item.FullPath)
        && new FileInfo(item.FullPath).Length == item.Entry.Size;

    // 对得上的记进进度记录，对不上的删掉，之后重新下载
    public static async Task RunAsync(
        IReadOnlyList<PatchCheckItem> items, UpdateJournal journal, TransferProgress progress, CancellationToken token)
    {
        if (items.Count == 0)
        {
            return;
        }

        var verified = new List<string>();
        var stale = 0;
        await Parallel.ForEachAsync(
            items,
            new ParallelOptions { MaxDegreeOfParallelism = FileDownloader.DefaultParallelism, CancellationToken = token },
            async (item, itemToken) =>
            {
                var md5 = await FileHash.Md5OfFileAsync(item.FullPath, itemToken);
                if (string.Equals(md5, item.Entry.Md5, StringComparison.OrdinalIgnoreCase))
                {
                    lock (verified)
                    {
                        verified.Add(UpdateJournal.VerifiedKey(item.Pack, item.Entry));
                    }
                }
                else
                {
                    Interlocked.Increment(ref stale);
                    Log.Warning("资源", $"已下载的补丁和清单对不上，重新下载：{item.Entry.Dest}");
                    SafeFile.TryDelete(item.FullPath);
                }

                progress.AddExisting(item.Entry.Size);
            });

        journal.MarkDone(verified);
        Log.Info("资源", $"核对已下载的补丁 {items.Count} 个，{stale} 个需要重新下载");
    }
}
