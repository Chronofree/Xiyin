namespace Xiyin.Core.Theming;

/// <summary>从壁纸上取到的主题色和明暗；取不到时为 null</summary>
public sealed record WallpaperColors(RgbColor? Accent = null, bool? IsBright = null);

/// <summary>判断壁纸是亮是暗，主题“跟随壁纸”时用</summary>
public static class WallpaperTone
{
    // 平均感知亮度达到这个值才算亮：不确定时用深色，和默认主题一致
    private const double BrightFrom = 0.66;

    /// <summary>
    /// 整张图的平均感知亮度（0～1），完全透明的图返回 null。
    /// pixels：按 B、G、R、A 顺序排列，每个像素 4 个字节
    /// </summary>
    public static double? Measure(ReadOnlySpan<byte> pixels)
    {
        var sum = 0.0;
        var count = 0;
        for (var i = 0; i + 3 < pixels.Length; i += 4)
        {
            if (pixels[i + 3] < 128)
            {
                continue;
            }

            sum += ColorMath.ToOklch(new RgbColor(pixels[i + 2], pixels[i + 1], pixels[i])).L;
            count++;
        }

        return count == 0 ? null : sum / count;
    }

    public static bool IsBright(double brightness) => brightness >= BrightFrom;
}
