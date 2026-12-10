namespace Xiyin.Core.Theming;

public static class AccentResolver
{
    /// <summary>深色主题的默认青色</summary>
    public static readonly RgbColor DefaultDark = new(0x5C, 0xC8, 0xD0);

    /// <summary>浅色主题的默认青色</summary>
    public static readonly RgbColor DefaultLight = new(0x0B, 0x6E, 0x78);

    /// <param name="custom">用户自定义的主题色；null 表示“跟随壁纸”</param>
    /// <param name="wallpaper">从当前壁纸提取到的颜色；null 表示还没取到或取不到</param>
    /// <param name="dark">true 算深色主题的颜色，false 算浅色主题的颜色</param>
    public static RgbColor Resolve(RgbColor? custom, RgbColor? wallpaper, bool dark)
    {
        if (custom is { } chosen)
        {
            return chosen;
        }

        if (wallpaper is { } extracted)
        {
            return AccentExtractor.AdjustForTheme(extracted, dark);
        }

        return dark ? DefaultDark : DefaultLight;
    }
}