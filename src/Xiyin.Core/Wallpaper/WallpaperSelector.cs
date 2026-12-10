namespace Xiyin.Core.Wallpaper;

public sealed record WallpaperDisplay(string? ImagePath, string? VideoPath);

public static class WallpaperSelector
{
    /// <param name="options">壁纸设置</param>
    /// <param name="officialImage">官方第一帧在缓存里的路径</param>
    /// <param name="officialVideo">官方视频在缓存里的路径</param>
    /// <param name="customVideoFrame">自选视频第一帧的路径</param>
    /// <param name="fileExists">判断文件是否存在</param>
    public static WallpaperDisplay Select(
        WallpaperOptions options,
        string? officialImage,
        string? officialVideo,
        string? customVideoFrame,
        Func<string, bool> fileExists)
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
        return new WallpaperDisplay(officialImage, options.PlayVideo ? officialVideo : null);
    }
}