using System.Globalization;

namespace Xiyin.Core.Theming;

public readonly record struct RgbColor(byte R, byte G, byte B)
{
    public static RgbColor? TryParse(string? text)
    {
        if (text is null || text.Length != 7 || text[0] != '#')
        {
            return null;
        }

        if (TryParseHexByte(text, 1, out var r)
            && TryParseHexByte(text, 3, out var g)
            && TryParseHexByte(text, 5, out var b))
        {
            return new RgbColor(r, g, b);
        }

        return null;
    }

    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";

    private static bool TryParseHexByte(string text, int start, out byte value) =>
        byte.TryParse(text.AsSpan(start, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
}

/// <summary>颜色计算：亮度、对比度、按背景选文字颜色</summary>
public static class ColorMath
{
    public static readonly RgbColor White = new(0xFF, 0xFF, 0xFF);
    public static readonly RgbColor NearBlack = new(0x1B, 0x1B, 0x1B);

    /// <summary>相对亮度：0 是纯黑，1 是纯白</summary>
    public static double RelativeLuminance(RgbColor color) =>
        0.2126 * Linearize(color.R) + 0.7152 * Linearize(color.G) + 0.0722 * Linearize(color.B);

    /// <summary>两色对比度：1（完全相同）到 21（黑白）</summary>
    public static double ContrastRatio(RgbColor a, RgbColor b)
    {
        var la = RelativeLuminance(a);
        var lb = RelativeLuminance(b);
        var lighter = Math.Max(la, lb);
        var darker = Math.Min(la, lb);
        return (lighter + 0.05) / (darker + 0.05);
    }

    public static RgbColor ChooseTextOn(RgbColor background) =>
        ContrastRatio(background, White) >= ContrastRatio(background, NearBlack) ? White : NearBlack;

    public static RgbColor Mix(RgbColor from, RgbColor to, double amount)
    {
        var t = Math.Clamp(amount, 0, 1); // 超出 0～1 的按边界处理
        return new RgbColor(Lerp(from.R, to.R, t), Lerp(from.G, to.G, t), Lerp(from.B, to.B, t));
    }

    /// <summary>在 OKLab 里混合：中间颜色比直接混合 RGB 干净</summary>
    public static RgbColor MixOklab(RgbColor from, RgbColor to, double amount)
    {
        var t = Math.Clamp(amount, 0, 1);
        var (l1, a1, b1) = ToOklab(from);
        var (l2, a2, b2) = ToOklab(to);
        var (r, g, b) = OklabToLinear(l1 + (l2 - l1) * t, a1 + (a2 - a1) * t, b1 + (b2 - b1) * t);
        return new RgbColor(ToSrgbByte(r), ToSrgbByte(g), ToSrgbByte(b));
    }

    /// <summary>转成色相（0～360）、饱和度（0～1）、亮度（0～1）</summary>
    public static (double H, double S, double L) ToHsl(RgbColor color)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2;
        var delta = max - min;
        if (delta == 0)
        {
            return (0, 0, l);
        }

        var s = delta / (1 - Math.Abs(2 * l - 1));
        var h = max == r ? 60 * ((g - b) / delta % 6)
            : max == g ? 60 * ((b - r) / delta + 2)
            : 60 * ((r - g) / delta + 4);

        return (h < 0 ? h + 360 : h, Math.Min(s, 1), l);
    }

    public static RgbColor FromHsl(double h, double s, double l)
    {
        s = Math.Clamp(s, 0, 1);
        l = Math.Clamp(l, 0, 1);
        var a = s * Math.Min(l, 1 - l);

        byte Channel(int n)
        {
            var k = (n + h / 30) % 12;
            var value = l - a * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1));
            return (byte)Math.Clamp(Math.Round(value * 255), 0, 255);
        }

        return new RgbColor(Channel(0), Channel(8), Channel(4));
    }

    /// <summary>转成 OKLCH：感知亮度 L（0～1）、彩度 C、色相 H（0～360）。同样的数值变化，各种颜色看起来变化差不多</summary>
    public static (double L, double C, double H) ToOklch(RgbColor color)
    {
        var (l, a, b) = ToOklab(color);
        var h = Math.Atan2(b, a) * 180 / Math.PI;
        return (l, Math.Sqrt(a * a + b * b), h < 0 ? h + 360 : h);
    }

    /// <summary>OKLCH 转回 RGB；超出可显示范围时逐步降低彩度</summary>
    public static RgbColor FromOklch(double l, double c, double h)
    {
        l = Math.Clamp(l, 0, 1);
        var radians = h * Math.PI / 180;
        var (r, g, b) = (0.0, 0.0, 0.0);
        for (var i = 0; i < 40; i++)
        {
            (r, g, b) = OklabToLinear(l, c * Math.Cos(radians), c * Math.Sin(radians));
            if (InGamut(r) && InGamut(g) && InGamut(b))
            {
                break;
            }

            c *= 0.95;
        }

        return new RgbColor(ToSrgbByte(r), ToSrgbByte(g), ToSrgbByte(b));
    }

    /// <summary>两色在 OKLab 里的距离：0.02 左右刚能看出，0.1 左右是明显的渐变</summary>
    public static double OklabDistance(RgbColor x, RgbColor y)
    {
        var (l1, a1, b1) = ToOklab(x);
        var (l2, a2, b2) = ToOklab(y);
        return Math.Sqrt((l1 - l2) * (l1 - l2) + (a1 - a2) * (a1 - a2) + (b1 - b2) * (b1 - b2));
    }

    private static (double L, double A, double B) ToOklab(RgbColor color)
    {
        double r = SrgbToLinear(color.R), g = SrgbToLinear(color.G), b = SrgbToLinear(color.B);
        var l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        var m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        var s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        return (
            0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
            1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
            0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
    }

    private static (double R, double G, double B) OklabToLinear(double lightness, double a, double b)
    {
        var l = Math.Pow(lightness + 0.3963377774 * a + 0.2158037573 * b, 3);
        var m = Math.Pow(lightness - 0.1055613458 * a - 0.0638541728 * b, 3);
        var s = Math.Pow(lightness - 0.0894841775 * a - 1.2914855480 * b, 3);
        return (
            4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s,
            -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s,
            -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s);
    }

    private static bool InGamut(double value) => value is >= -0.0001 and <= 1.0001;

    private static double SrgbToLinear(byte channel)
    {
        var c = channel / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static byte ToSrgbByte(double linear)
    {
        var v = Math.Clamp(linear, 0, 1);
        var srgb = v <= 0.0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055;
        return (byte)Math.Clamp(Math.Round(srgb * 255), 0, 255);
    }

    private static byte Lerp(byte a, byte b, double t) => (byte)Math.Round(a + (b - a) * t);

    private static double Linearize(byte channel)
    {
        var c = channel / 255.0;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }
}