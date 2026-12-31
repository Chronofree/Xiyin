using Xiyin.Core.Theming;

namespace Xiyin.Core.Gacha;

// 抽数条的颜色：按欧气值从红经过黄渐变到绿。红和绿不直接混合，否则中间会发灰
public static class LuckColors
{
    private static readonly (RgbColor Bad, RgbColor Middle, RgbColor Good) Dark =
        (new(0xFF, 0x6B, 0x6B), new(0xF2, 0xCF, 0x5B), new(0x5B, 0xD6, 0x8A));

    private static readonly (RgbColor Bad, RgbColor Middle, RgbColor Good) Light =
        (new(0xD2, 0x3B, 0x33), new(0xB5, 0x89, 0x00), new(0x1B, 0x91, 0x50));

    public static RgbColor For(double score, bool dark)
    {
        var (bad, middle, good) = dark ? Dark : Light;
        return score < 0.5
            ? ColorMath.MixOklab(bad, middle, score * 2)
            : ColorMath.MixOklab(middle, good, score * 2 - 1);
    }
}
