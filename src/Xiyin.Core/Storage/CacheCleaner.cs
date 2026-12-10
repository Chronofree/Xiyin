using Xiyin.Core.Game;
using Xiyin.Core.Resource;

namespace Xiyin.Core.Storage;

// SkippedFiles：正在使用、删不掉的文件数
public sealed record CacheClearResult(long FreedBytes, int SkippedFiles);

public interface ICacheCleaner
{
    // 缓存占用的字节数
    long Measure();

    // 删除能删的缓存文件；缓存目录本身保留
    CacheClearResult Clear();
}

// data\cache 下都能重新下载或生成：壁纸、自选视频第一帧、截图缩略图、社区图片
public sealed class CacheCleaner(DataPaths paths) : ICacheCleaner
{
    public string[] Directories { get; } =
    [
        paths.WallpaperCacheDirectory,
        paths.VideoFrameCacheDirectory,
        paths.ScreenshotThumbnailDirectory,
        paths.CommunityImageDirectory,
    ];

    public long Measure()
    {
        long total = 0;
        foreach (var file in Files())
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

    public CacheClearResult Clear()
    {
        long freed = 0;
        var skipped = 0;
        foreach (var file in Files())
        {
            try
            {
                var length = new FileInfo(file).Length;
                File.Delete(file);
                freed += length;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                skipped++;
            }
        }

        foreach (var directory in Directories)
        {
            RemoveEmptySubdirectories(directory);
        }

        return new CacheClearResult(freed, skipped);
    }

    private List<string> Files()
    {
        var files = new List<string>();
        foreach (var directory in Directories)
        {
            try
            {
                if (Directory.Exists(directory))
                {
                    files.AddRange(Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        return files;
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

public static class CacheText
{
    private const string Contents = "壁纸、截图缩略图、社区图标";

    public static string Summary(long bytes) =>
        bytes <= 0 ? $"{Contents} · 没有缓存" : $"{Contents} · 共 {ResourceText.Size(bytes)}";

    public static Notice Cleared(CacheClearResult result)
    {
        if (result.FreedBytes <= 0 && result.SkippedFiles == 0)
        {
            return new Notice(NoticeKind.Info, "没有需要清除的缓存", "");
        }

        var text = result.SkippedFiles > 0 ? $"{result.SkippedFiles} 个文件正在使用，没有清除。" : "";
        return result.FreedBytes > 0
            ? new Notice(NoticeKind.Success, $"已清除 {ResourceText.Size(result.FreedBytes)}", text)
            : new Notice(NoticeKind.Info, "缓存正在使用", text);
    }
}
