namespace Xiyin.Core.Theming;

/// <summary>
/// 导航、信息卡、按钮、提示、菜单共用的底色：掺壁纸的颜色，和壁纸同一色调。
/// 颜色只有一种，菜单和提示盖在文字上，不透明度更高
/// </summary>
public static class SurfacePalette
{
    // 壁纸是纯白或纯黑时，次要文字也看得清
    public const byte DarkAlpha = 0xDB;
    public const byte LightAlpha = 0xDB;

    public const byte DarkMenuAlpha = 0xF0;
    public const byte LightMenuAlpha = 0xF5;

    private const double DarkTint = 0.4;
    private const double LightTint = 0.5;

    // 壁纸颜色的饱和度低于这个值时，染色按比例减弱，灰色壁纸得到灰色底
    private const double FullTintSaturation = 0.4;

    public static RgbColor For(RgbColor wallpaper, bool dark)
    {
        var (h, s, _) = ColorMath.ToHsl(wallpaper);
        var tint = (dark ? DarkTint : LightTint) * Math.Min(1, s / FullTintSaturation);
        return ColorMath.FromHsl(h, tint, dark ? 0.14 : 0.955);
    }
}
