using Xiyin.Core.Game;
using Xiyin.Core.Resource;

namespace Xiyin.Core.Storage;

public enum CacheKind
{
    // 官方壁纸和自选视频的第一帧
    Wallpaper,
    CommunityImage,
    Screenshot,
}

// 各类缓存占用的字节数
public sealed record CacheUsage(long Wallpaper, long CommunityImage, long Screenshot)
{
    public long Total => Wallpaper + CommunityImage + Screenshot;

    public long this[CacheKind kind] => kind switch
    {
        CacheKind.Wallpaper => Wallpaper,
        CacheKind.CommunityImage => CommunityImage,
        _ => Screenshot,
    };
}

// SkippedFiles：正在使用、删不掉的文件数
public sealed record CacheClearResult(long FreedBytes, int SkippedFiles)
{
    public static readonly CacheClearResult Empty = new(0, 0);

    public CacheClearResult Add(CacheClearResult other) =>
        new(FreedBytes + other.FreedBytes, SkippedFiles + other.SkippedFiles);
}

public interface ICacheCleaner
{
    CacheUsage Measure();

    // 删除能删的缓存文件；缓存目录本身保留
    CacheClearResult Clear();

    CacheClearResult ClearKind(CacheKind kind);
}

// data\cache 下都能重新下载或生成：壁纸、自选视频第一帧、截图缩略图、社区图片
public sealed class CacheCleaner(DataPaths paths) : ICacheCleaner
{
    public CacheUsage Measure() => new(
        MeasureKind(CacheKind.Wallpaper),
        MeasureKind(CacheKind.CommunityImage),
        MeasureKind(CacheKind.Screenshot));

    public CacheClearResult Clear() =>
        Enum.GetValues<CacheKind>().Aggregate(CacheClearResult.Empty, (sum, kind) => sum.Add(ClearKind(kind)));

    public CacheClearResult ClearKind(CacheKind kind) =>
        DirectoriesOf(kind).Aggregate(CacheClearResult.Empty, (sum, directory) => sum.Add(CacheFiles.Delete(directory)));

    private long MeasureKind(CacheKind kind) => DirectoriesOf(kind).Sum(directory => CacheFiles.Measure(directory));

    private string[] DirectoriesOf(CacheKind kind) => kind switch
    {
        CacheKind.Wallpaper => [paths.WallpaperCacheDirectory, paths.VideoFrameCacheDirectory],
        CacheKind.CommunityImage => [paths.CommunityImageDirectory],
        _ => [paths.ScreenshotThumbnailDirectory],
    };
}

public static class CacheText
{
    private const string Empty = "暂无缓存";

    public static string Summary(long bytes) =>
        bytes <= 0 ? Empty : $"已占用 {ResourceText.Size(bytes)}，清除后将在需要时重新获取";

    // 展开后每一类的说明
    public static string Detail(CacheKind kind, long bytes)
    {
        if (bytes <= 0)
        {
            return Empty;
        }

        var size = $"已占用 {ResourceText.Size(bytes)}";
        return kind == CacheKind.CommunityImage ? $"{size}，包括角色头像、武器图标与签到物品图标" : size;
    }

    public static Notice Cleared(CacheClearResult result)
    {
        if (result.FreedBytes <= 0 && result.SkippedFiles == 0)
        {
            return new Notice(NoticeKind.Info, "暂无可清除的缓存", "");
        }

        var text = result.SkippedFiles > 0 ? $"{result.SkippedFiles} 个文件正在使用，未能清除" : "";
        return result.FreedBytes > 0
            ? new Notice(NoticeKind.Success, $"已清除 {ResourceText.Size(result.FreedBytes)}", text)
            : new Notice(NoticeKind.Info, "缓存正在使用", text);
    }
}
