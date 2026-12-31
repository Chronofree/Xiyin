using Xiyin.Core.Theming;

namespace Xiyin.Tests.Theming;

public sealed class SurfacePaletteTests
{
    private static readonly RgbColor Blue = new(0x5C, 0x6C, 0xD8);
    private static readonly RgbColor Black = new(0, 0, 0);

    // 浅色主题的底色接近白色，取整后色相不稳定，只测深色
    [Fact]
    public void 底色和壁纸同一色相()
    {
        var (h, _, _) = ColorMath.ToHsl(Blue);

        var (surface, _, _) = ColorMath.ToHsl(SurfacePalette.For(Blue, dark: true));

        Assert.InRange(surface, h - 10, h + 10);
    }

    [Fact]
    public void 深色主题底色够暗_浅色主题底色够亮()
    {
        Assert.True(ColorMath.RelativeLuminance(SurfacePalette.For(Blue, dark: true)) < 0.06);
        Assert.True(ColorMath.RelativeLuminance(SurfacePalette.For(Blue, dark: false)) > 0.8);
    }

    [Theory]
    [InlineData("#5C6CD8")]
    [InlineData("#5CC8D0")]
    [InlineData("#E07A5F")]
    [InlineData("#FFD400")]
    [InlineData("#808080")]
    public void 最亮和最暗的壁纸上_次要文字都看得清(string hex)
    {
        var wallpaper = RgbColor.TryParse(hex)!.Value;

        // 壁纸和文字颜色最接近时最难看清：深色主题配纯白，浅色主题配纯黑
        var dark = ColorMath.Mix(ColorMath.White, SurfacePalette.For(wallpaper, dark: true), SurfacePalette.DarkAlpha / 255.0);
        var light = ColorMath.Mix(Black, SurfacePalette.For(wallpaper, dark: false), SurfacePalette.LightAlpha / 255.0);

        // 次要文字的不透明度是 78%
        Assert.True(ColorMath.ContrastRatio(dark, ColorMath.Mix(dark, ColorMath.White, 0.78)) >= 4.5);
        Assert.True(ColorMath.ContrastRatio(light, ColorMath.Mix(light, Black, 0.78)) >= 4.5);
    }

    [Fact]
    public void 灰色壁纸_底色也是灰色()
    {
        var (_, s, _) = ColorMath.ToHsl(SurfacePalette.For(new RgbColor(0x80, 0x80, 0x80), dark: true));

        Assert.Equal(0, s, precision: 6);
    }
}
