namespace Xiyin.Core.Wallpaper;

/// <summary>壁纸支持的文件格式：按扩展名区分图片和视频</summary>
public static class WallpaperFormats
{
    /// <summary>图片</summary>
    public static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".webp", ".bmp"];

    public static readonly string[] VideoExtensions = [".mp4", ".m4v", ".mov", ".wmv", ".mkv"];

    public static bool IsImage(string? path) => HasExtension(path, ImageExtensions);

    public static bool IsVideo(string? path) => HasExtension(path, VideoExtensions);

    private static bool HasExtension(string? path, string[] extensions) =>
        !string.IsNullOrWhiteSpace(path)
        && extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
}