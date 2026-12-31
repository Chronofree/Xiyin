namespace Xiyin.Core.Theming;

/// <summary>主题模式：深色 / 浅色 / 跟随壁纸（亮壁纸用浅色，暗壁纸用深色）。顺序和设置页的选项一致</summary>
public enum ThemeMode
{
    Dark,
    Light,
    Wallpaper,
}

/// <summary>
/// 外观设置。默认深色主题；颜色为 null 表示用默认值：
/// 主题色跟随壁纸，字体颜色“自动”（深色主题白、浅色主题近黑）。
/// </summary>
public sealed record AppearanceOptions(
    ThemeMode Theme = ThemeMode.Dark,
    RgbColor? AccentColor = null,
    RgbColor? TextColorDark = null,
    RgbColor? TextColorLight = null);