using Xiyin.Core.Storage;

namespace Xiyin.Core.Theming;

public interface IAppearanceSettings
{
    AppearanceOptions Get();

    void Save(AppearanceOptions options);

    /// <summary>上次壁纸是亮是暗：启动时壁纸还没读出来，先用它，避免先深后浅闪一下</summary>
    bool GetWallpaperIsBright();

    void SaveWallpaperIsBright(bool value);
}

public sealed class AppearanceSettings(ISettingStore settings) : IAppearanceSettings
{
    private const string RemovedSystemTheme = "System";

    public AppearanceOptions Get() => new(
        ParseTheme(settings.Get(SettingKeys.AppearanceTheme)),
        RgbColor.TryParse(settings.Get(SettingKeys.AppearanceAccentColor)),
        RgbColor.TryParse(settings.Get(SettingKeys.AppearanceTextColorDark)),
        RgbColor.TryParse(settings.Get(SettingKeys.AppearanceTextColorLight)));

    public void Save(AppearanceOptions options)
    {
        settings.Set(SettingKeys.AppearanceTheme, options.Theme.ToString());
        settings.Set(SettingKeys.AppearanceAccentColor, options.AccentColor?.ToHex() ?? "");
        settings.Set(SettingKeys.AppearanceTextColorDark, options.TextColorDark?.ToHex() ?? "");
        settings.Set(SettingKeys.AppearanceTextColorLight, options.TextColorLight?.ToHex() ?? "");
    }

    public bool GetWallpaperIsBright() => settings.Get(SettingKeys.AppearanceWallpaperIsBright) == bool.TrueString;

    public void SaveWallpaperIsBright(bool value) =>
        settings.Set(SettingKeys.AppearanceWallpaperIsBright, value.ToString());

    // 0.8 以前的“跟随系统”已去掉，改为跟随壁纸
    private static ThemeMode ParseTheme(string? text) =>
        text == RemovedSystemTheme ? ThemeMode.Wallpaper
        : Enum.TryParse<ThemeMode>(text, out var value) && Enum.IsDefined(value) ? value
        : ThemeMode.Dark;
}