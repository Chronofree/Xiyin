using Xiyin.Core.Theming;

namespace Xiyin.Tests.Theming;

public sealed class SurfacePaletteTests
{
    private static readonly RgbColor Blue = new(0x5C, 0x6C, 0xD8);

    // 浅色主题的底色接近白色，取整后色相不稳定，只测深色
    [Fact]
    public void 底色和主题色同一色相_只染一点()
    {
        var (h, _, _) = ColorMath.ToHsl(Blue);

        var (fh, fs, _) = ColorMath.ToHsl(SurfacePalette.For(Blue, dark: true).FloatingTop);

        Assert.InRange(fh, h - 10, h + 10);
        Assert.InRange(fs, 0.05, 0.3);
    }

    [Fact]
    public void 深色主题_菜单比浮层稍暗()
    {
        var c = SurfacePalette.For(Blue, dark: true);

        Assert.True(ColorMath.RelativeLuminance(c.Menu) < ColorMath.RelativeLuminance(c.FloatingTop));
    }

    [Fact]
    public void 深色主题底色够暗_浅色主题底色够亮()
    {
        Assert.True(ColorMath.RelativeLuminance(SurfacePalette.For(Blue, dark: true).FloatingTop) < 0.06);
        Assert.True(ColorMath.RelativeLuminance(SurfacePalette.For(Blue, dark: false).FloatingBottom) > 0.8);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 浮层上亮下暗(bool dark)
    {
        var c = SurfacePalette.For(Blue, dark);

        Assert.True(ColorMath.RelativeLuminance(c.FloatingTop) > ColorMath.RelativeLuminance(c.FloatingBottom));
    }

    [Theory]
    [InlineData("#5C6CD8")]
    [InlineData("#5CC8D0")]
    [InlineData("#E07A5F")]
    [InlineData("#808080")]
    public void 浮层两端_默认文字都看得清(string hex)
    {
        var accent = RgbColor.TryParse(hex)!.Value;
        var dark = SurfacePalette.For(accent, dark: true);
        var light = SurfacePalette.For(accent, dark: false);

        Assert.True(ColorMath.ContrastRatio(dark.FloatingTop, ColorMath.White) >= 7);
        Assert.True(ColorMath.ContrastRatio(light.FloatingBottom, ColorMath.NearBlack) >= 7);
    }

    [Fact]
    public void 灰色主题色_底色也是灰色()
    {
        var (_, s, _) = ColorMath.ToHsl(SurfacePalette.For(new RgbColor(0x80, 0x80, 0x80), dark: true).FloatingTop);

        Assert.Equal(0, s, precision: 6);
    }
}
