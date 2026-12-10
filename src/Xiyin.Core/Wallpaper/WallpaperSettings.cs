using Xiyin.Core.Storage;

namespace Xiyin.Core.Wallpaper;

public interface IWallpaperSettings
{
    WallpaperOptions Get();

    void Save(WallpaperOptions options);
}

public sealed class WallpaperSettings(ISettingStore settings) : IWallpaperSettings
{
    public WallpaperOptions Get() => new(
        Enum.TryParse<WallpaperSource>(settings.Get(SettingKeys.WallpaperSource), out var source) && Enum.IsDefined(source)
            ? source
            : WallpaperSource.Official,
        NullIfEmpty(settings.Get(SettingKeys.WallpaperCustomPath)),
        ParseBool(settings.Get(SettingKeys.WallpaperPlayVideo), fallback: true),
        ParseBool(settings.Get(SettingKeys.WallpaperManuallyPaused), fallback: false));

    public void Save(WallpaperOptions options)
    {
        settings.Set(SettingKeys.WallpaperSource, options.Source.ToString());
        settings.Set(SettingKeys.WallpaperCustomPath, options.CustomPath ?? "");
        settings.Set(SettingKeys.WallpaperPlayVideo, options.PlayVideo.ToString());
        settings.Set(SettingKeys.WallpaperManuallyPaused, options.ManuallyPaused.ToString());
    }

    private static bool ParseBool(string? text, bool fallback) =>
        bool.TryParse(text, out var value) ? value : fallback;

    private static string? NullIfEmpty(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text;
}