namespace Xiyin.Core.Theming;

/// <summary>
/// 浮在壁纸上的底色：灵动岛、信息卡、按钮共用一层，菜单一层。
/// FloatingTop、FloatingBottom：浮层从上到下由亮到暗，看起来有厚度
/// </summary>
public sealed record SurfaceColors(RgbColor FloatingTop, RgbColor FloatingBottom, RgbColor Menu);

/// <summary>按主题色的色相给中性底色染一点色，和壁纸同一色调</summary>
public static class SurfacePalette
{
    private const double DarkTint = 0.14;
    private const double LightTint = 0.22;

    // 主题色饱和度低于这个值时，染色按比例减弱，灰色主题色得到灰色底
    private const double FullTintSaturation = 0.4;

    public static SurfaceColors For(RgbColor accent, bool dark)
    {
        var (h, s, _) = ColorMath.ToHsl(accent);
        var tint = (dark ? DarkTint : LightTint) * Math.Min(1, s / FullTintSaturation);

        return dark
            ? new SurfaceColors(Shade(0.235), Shade(0.2), Shade(0.19))
            : new SurfaceColors(Shade(1), Shade(0.97), Shade(0.985));

        RgbColor Shade(double lightness) => ColorMath.FromHsl(h, tint, lightness);
    }
}
