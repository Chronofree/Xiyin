namespace Xiyin.Core.Wallpaper;

// SloganPath：宣传标题图，只在显示官方壁纸时有
public sealed record WallpaperDisplay(string? ImagePath, string? VideoPath, string? SloganPath = null);

public static class WallpaperSelector
{
    // 没选自选文件，或自选文件不能用时，显示官方壁纸
    public static bool UsesOfficial(WallpaperOptions options, Func<string, bool> fileExists) =>
        options.Source != WallpaperSource.Custom
        || options.CustomPath is not { } custom
        || !fileExists(custom)
        || !(WallpaperFormats.IsImage(custom) || WallpaperFormats.IsVideo(custom));

    /// <param name="options">壁纸设置</param>
    /// <param name="officialImage">官方第一帧在缓存里的路径</param>
    /// <param name="officialVideo">官方视频在缓存里的路径</param>
    /// <param name="customVideoFrame">自选视频第一帧的路径</param>
    /// <param name="fileExists">判断文件是否存在</param>
    /// <param name="officialSlogan">官方宣传标题图在缓存里的路径</param>
    public static WallpaperDisplay Select(
        WallpaperOptions options,
        string? officialImage,
        string? officialVideo,
        string? customVideoFrame,
        Func<string, bool> fileExists,
        string? officialSlogan = null)
    {
        if (options.Source == WallpaperSource.Custom
            && options.CustomPath is { } custom
            && fileExists(custom))
        {
            if (WallpaperFormats.IsImage(custom))
            {
                return new WallpaperDisplay(custom, null);
            }

            if (WallpaperFormats.IsVideo(custom))
            {
                return new WallpaperDisplay(
                    customVideoFrame ?? officialImage,
                    options.PlayVideo ? custom : null);
            }

        }
        return new WallpaperDisplay(
            officialImage,
            options.PlayVideo ? officialVideo : null,
            officialImage is null ? null : officialSlogan);
    }
}