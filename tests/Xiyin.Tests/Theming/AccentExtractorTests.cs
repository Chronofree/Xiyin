using Xiyin.Core.Theming;

namespace Xiyin.Tests.Theming;

public sealed class AccentExtractorTests
{
    private static readonly RgbColor DarkCard = new(0x26, 0x28, 0x30);
    private static readonly RgbColor LightCard = new(0xF2, 0xF2, 0xF4);

    // 生成 count 个同色像素，按 B、G、R、A 排列
    private static byte[] Fill(RgbColor color, int count, byte alpha = 255)
    {
        var pixels = new byte[count * 4];
        for (var i = 0; i < count; i++)
        {
            pixels[i * 4] = color.B;
            pixels[i * 4 + 1] = color.G;
            pixels[i * 4 + 2] = color.R;
            pixels[i * 4 + 3] = alpha;
        }

        return pixels;
    }

    [Fact]
    public void 大片灰色加少量蓝色_取蓝色()
    {
        var blue = new RgbColor(0x20, 0x60, 0xD0);
        byte[] pixels = [.. Fill(new RgbColor(0x80, 0x80, 0x80), 900), .. Fill(blue, 100)];

        Assert.Equal(blue, AccentExtractor.Extract(pixels));
    }

    [Fact]
    public void 两种颜色_取鲜艳且多的那种()
    {
        var red = new RgbColor(0xE0, 0x30, 0x30);
        var dullGreen = new RgbColor(0x60, 0x80, 0x60);
        byte[] pixels = [.. Fill(red, 400), .. Fill(dullGreen, 600)];

        Assert.Equal(red, AccentExtractor.Extract(pixels));
    }

    [Fact]
    public void 全是灰色_或者全透明_返回null()
    {
        Assert.Null(AccentExtractor.Extract(Fill(new RgbColor(0x80, 0x80, 0x80), 100)));
        Assert.Null(AccentExtractor.Extract(Fill(new RgbColor(0xE0, 0x30, 0x30), 100, alpha: 0)));
    }

    [Fact]
    public void 深色主题下太暗的颜色会调亮到看得清()
    {
        var adjusted = AccentExtractor.AdjustForTheme(new RgbColor(0x1E, 0x2A, 0x38), dark: true);

        Assert.True(ColorMath.ContrastRatio(adjusted, DarkCard) >= 3);
    }

    [Fact]
    public void 浅色主题下太亮的颜色会调暗到看得清()
    {
        var adjusted = AccentExtractor.AdjustForTheme(new RgbColor(0xF2, 0xC4, 0x62), dark: false);

        Assert.True(ColorMath.ContrastRatio(adjusted, LightCard) >= 3);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 偏灰的壁纸色_保留色相_提高饱和度(bool dark)
    {
        var lavender = new RgbColor(0x6E, 0x6F, 0x9E);
        var (h, _, _) = ColorMath.ToHsl(lavender);

        var (ah, as_, _) = ColorMath.ToHsl(AccentExtractor.AdjustForTheme(lavender, dark));

        Assert.InRange(ah, h - 5, h + 5);
        Assert.True(as_ >= 0.4);
    }

    [Fact]
    public void 同一个壁纸色_深色主题比浅色主题亮()
    {
        var color = new RgbColor(0x6E, 0x6F, 0x9E);

        var dark = AccentExtractor.AdjustForTheme(color, dark: true);
        var light = AccentExtractor.AdjustForTheme(color, dark: false);

        Assert.True(ColorMath.RelativeLuminance(dark) > ColorMath.RelativeLuminance(light));
    }

    [Theory]
    [InlineData("#F2E030")] // 亮黄
    [InlineData("#30E0F2")] // 亮青
    [InlineData("#2030A0")] // 深蓝
    public void 各种色相_两种主题下都看得清(string hex)
    {
        var color = RgbColor.TryParse(hex)!.Value;

        Assert.True(ColorMath.ContrastRatio(AccentExtractor.AdjustForTheme(color, dark: true), DarkCard) >= 3);
        Assert.True(ColorMath.ContrastRatio(AccentExtractor.AdjustForTheme(color, dark: false), LightCard) >= 3);
    }
}