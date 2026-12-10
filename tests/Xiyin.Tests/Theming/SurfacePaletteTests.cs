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

        var (fh, fs, _) = ColorMath.ToHsl(SurfacePalette.For(Blue, dark: true).Floating);

        Assert.InRange(fh, h - 10, h + 10);
        Assert.InRange(fs, 0.05, 0.3);
    }

    [Fact]
    public void 深色主题_菜单比浮层稍暗()
    {
        var c = SurfacePalette.For(Blue, dark: true);

        Assert.True(ColorMath.RelativeLuminance(c.Menu) < ColorMath.RelativeLuminance(c.Floating));
    }

    [Fact]
    public void 深色主题底色够暗_浅色主题底色够亮()
    {
        Assert.True(ColorMath.RelativeLuminance(SurfacePalette.For(Blue, dark: true).Floating) < 0.05);
        Assert.True(ColorMath.RelativeLuminance(SurfacePalette.For(Blue, dark: false).Floating) > 0.85);
    }

    [Fact]
    public void 灰色主题色_底色也是灰色()
    {
        var (_, s, _) = ColorMath.ToHsl(SurfacePalette.For(new RgbColor(0x80, 0x80, 0x80), dark: true).Floating);

        Assert.Equal(0, s, precision: 6);
    }
}
