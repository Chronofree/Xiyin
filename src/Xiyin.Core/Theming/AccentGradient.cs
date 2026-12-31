namespace Xiyin.Core.Theming;

/// <summary>主题色按钮的渐变两端、下方柔光、“开始游戏”上星环的颜色</summary>
public sealed record AccentGradientColors(RgbColor Start, RgbColor End, RgbColor Glow, RgbColor Ring);

/// <summary>
/// 在主题色左右各偏一点色相，左上略亮、右下略深。
/// 在 OKLCH 里计算，不同主题色的渐变看起来一样明显。
/// 深色文字时多提亮一端，浅色文字时多压暗一端，不影响文字清晰
/// </summary>
public static class AccentGradient
{
    private const double HueShift = 14;
    private const double LightnessShift = 0.055;
    private const double ExtraShift = 0.02;
    private const double GlowDarken = 0.10;
    private const double RingLightness = 0.36;
    private const double RingMaxChroma = 0.11;

    public static AccentGradientColors For(RgbColor accent)
    {
        var (l, c, h) = ColorMath.ToOklch(accent);
        var lightText = ColorMath.ChooseTextOn(accent) == ColorMath.White;
        var lighten = LightnessShift + (lightText ? 0 : ExtraShift);
        var darken = LightnessShift + (lightText ? ExtraShift : 0);

        return new AccentGradientColors(
            ColorMath.FromOklch(l + lighten, c, Wrap(h - HueShift)),
            ColorMath.FromOklch(l - darken, c, Wrap(h + HueShift)),
            ColorMath.FromOklch(l - GlowDarken, c, h),
            // 跟着按钮文字的深浅：白字用白色，深色字用主题色的深色调
            lightText ? ColorMath.White : ColorMath.FromOklch(RingLightness, Math.Min(c, RingMaxChroma), h));
    }

    private static double Wrap(double hue) => (hue % 360 + 360) % 360;
}
