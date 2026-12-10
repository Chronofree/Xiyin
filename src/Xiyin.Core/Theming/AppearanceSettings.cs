using Xiyin.Core.Storage;

namespace Xiyin.Core.Theming;

public interface IAppearanceSettings
{
    AppearanceOptions Get();

    void Save(AppearanceOptions options);
}

public sealed class AppearanceSettings(ISettingStore settings) : IAppearanceSettings
{
    public AppearanceOptions Get() => new(
        ParseEnum(settings.Get(SettingKeys.AppearanceTheme), ThemeMode.Dark),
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

    private static T ParseEnum<T>(string? text, T fallback) where T : struct, Enum =>
        Enum.TryParse<T>(text, out var value) && Enum.IsDefined(value) ? value : fallback;
}