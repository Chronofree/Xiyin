namespace Xiyin.Core.Theming;

public static class AccentExtractor
{
    private const int BucketCount = 12;
    private const double MinSaturation = 0.2;
    private const double MinBrightness = 0.15;
    private const double MinContrast = 3.0;

    // 调整后主题色的饱和度范围和起始亮度
    private const double MinAccentSaturation = 0.45;
    private const double MaxAccentSaturation = 0.85;
    private const double DarkLightness = 0.68;
    private const double LightLightness = 0.40;
    private const double LightnessStep = 0.04;

    private static readonly RgbColor DarkCardBackground = new(0x26, 0x28, 0x30);
    private static readonly RgbColor LightCardBackground = new(0xF2, 0xF2, 0xF4);
    private static readonly RgbColor Black = new(0, 0, 0);

    /// <summary>
    /// pixels：按 B、G、R、A 顺序排列，每个像素 4 个字节（Windows 解码图片的默认格式）
    /// 整张图都是灰色或透明时返回 null
    /// </summary>
    public static RgbColor? Extract(ReadOnlySpan<byte> pixels)
    {
        var weights = new double[BucketCount];
        var sumR = new double[BucketCount];
        var sumG = new double[BucketCount];
        var sumB = new double[BucketCount];

        for (var i = 0; i + 3 < pixels.Length; i += 4)
        {
            byte b = pixels[i], g = pixels[i + 1], r = pixels[i + 2], a = pixels[i + 3];
            if (a < 128)
            {
                continue;
            }

            var (hue, saturation, brightness) = ToHsv(r, g, b);
            if (saturation < MinSaturation || brightness < MinBrightness)
            {
                continue;
            }

            var weight = saturation * brightness;
            var bucket = Math.Min(BucketCount - 1, (int)(hue / (360.0 / BucketCount)));
            weights[bucket] += weight;
            sumR[bucket] += r * weight;
            sumG[bucket] += g * weight;
            sumB[bucket] += b * weight;
        }

        var best = 0;
        for (var i = 1; i < BucketCount; i++)
        {
            if (weights[i] > weights[best])
            {
                best = i;
            }
        }

        if (weights[best] <= 0)
        {
            return null;
        }

        var w = weights[best];
        return new RgbColor(ToByte(sumR[best] / w), ToByte(sumG[best] / w), ToByte(sumB[best] / w));
    }

    /// <summary>
    /// 壁纸色变成主题色：保留色相，饱和度限制在一定范围内，
    /// 深色主题统一偏亮、浅色主题统一偏深；和卡片背景对比度不到 3:1 时再继续调
    /// </summary>
    public static RgbColor AdjustForTheme(RgbColor color, bool dark)
    {
        var background = dark ? DarkCardBackground : LightCardBackground;
        var (h, s, _) = ColorMath.ToHsl(color);
        s = Math.Clamp(s, MinAccentSaturation, MaxAccentSaturation);

        var l = dark ? DarkLightness : LightLightness;
        while (l is > 0 and < 1)
        {
            var candidate = ColorMath.FromHsl(h, s, l);
            if (ColorMath.ContrastRatio(candidate, background) >= MinContrast)
            {
                return candidate;
            }

            l += dark ? LightnessStep : -LightnessStep;
        }

        return dark ? ColorMath.White : Black;
    }

    // RGB 转色相（0～360）、饱和度（0～1）、亮度（0～1）
    private static (double Hue, double Saturation, double Brightness) ToHsv(byte r, byte g, byte b)
    {
        double rf = r / 255.0, gf = g / 255.0, bf = b / 255.0;
        var max = Math.Max(rf, Math.Max(gf, bf));
        var min = Math.Min(rf, Math.Min(gf, bf));
        var delta = max - min;

        double hue = 0;
        if (delta > 0)
        {
            if (max == rf)
            {
                hue = 60 * ((gf - bf) / delta % 6);
            }
            else if (max == gf)
            {
                hue = 60 * ((bf - rf) / delta + 2);
            }
            else
            {
                hue = 60 * ((rf - gf) / delta + 4);
            }
        }

        if (hue < 0)
        {
            hue += 360;
        }

        var saturation = max == 0 ? 0 : delta / max;
        return (hue, saturation, max);
    }

    private static byte ToByte(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
}