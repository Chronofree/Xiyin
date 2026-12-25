namespace Xiyin.Core.Storage;

// 缓存目录里的文件操作；文件的修改时间当作上次使用的时间
public static class CacheFiles
{
    // 一天内记过的不再写，减少写盘
    public static readonly TimeSpan MarkInterval = TimeSpan.FromDays(1);

    public static void MarkUsed(string path, DateTimeOffset now)
    {
        try
        {
            if (now.UtcDateTime - File.GetLastWriteTimeUtc(path) >= MarkInterval)
            {
                File.SetLastWriteTimeUtc(path, now.UtcDateTime);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    public static long Measure(string directory)
    {
        long total = 0;
        foreach (var file in List(directory))
        {
            try
            {
                total += new FileInfo(file).Length;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        return total;
    }

    // unusedSince：只删这个时间以后没用过的，不填则全部删除；正在使用的跳过
    public static CacheClearResult Delete(string directory, DateTimeOffset? unusedSince = null)
    {
        long freed = 0;
        var skipped = 0;
        foreach (var file in List(directory))
        {
            try
            {
                var info = new FileInfo(file);
                if (unusedSince is { } since && info.LastWriteTimeUtc > since.UtcDateTime)
                {
                    continue;
                }

                var length = info.Length;
                info.Delete();
                freed += length;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                skipped++;
            }
        }

        RemoveEmptySubdirectories(directory);
        return new CacheClearResult(freed, skipped);
    }

    private static List<string> List(string directory)
    {
        try
        {
            return Directory.Exists(directory)
                ? Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).ToList()
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // 从最深的开始删，非空的会抛异常，跳过即可
    private static void RemoveEmptySubdirectories(string directory)
    {
        try
        {
            if (!Directory.Exists(directory))
            {
                return;
            }

            foreach (var sub in Directory.GetDirectories(directory, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
            {
                try
                {
                    Directory.Delete(sub);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
