namespace Xiyin.Core.Wallpaper;

/// <summary>壁纸来源：官方当期壁纸 / 用户自选文件（图片或视频，按扩展名区分）</summary>
public enum WallpaperSource
{
    Official,
    Custom,
}

/// <summary>
/// 壁纸设置
/// CustomPath：自选文件的完整路径，来源为 Custom 时使用
/// PlayVideo：“播放视频壁纸”开关，默认打开
/// </summary>
public sealed record WallpaperOptions(
    WallpaperSource Source = WallpaperSource.Official,
    string? CustomPath = null,
    bool PlayVideo = true,
    bool ManuallyPaused = false);

// SloganUrl：宣传标题图，官方没给时为 null
public sealed record OfficialWallpaper(string Key, string? VideoUrl, string? ImageUrl, string? SloganUrl = null);