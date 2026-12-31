using Xiyin.Core.Theming;

namespace Xiyin.Tests.Theming;

public sealed class WallpaperToneTests
{
    private static byte[] Pixels(params (byte R, byte G, byte B, byte A)[] colors) =>
        colors.SelectMany(c => new[] { c.B, c.G, c.R, c.A }).ToArray();

    [Fact]
    public void 纯白是1_纯黑是0()
    {
        Assert.Equal(1, WallpaperTone.Measure(Pixels((255, 255, 255, 255)))!.Value, precision: 2);
        Assert.Equal(0, WallpaperTone.Measure(Pixels((0, 0, 0, 255)))!.Value, precision: 2);
    }

    [Fact]
    public void 透明的像素不算()
    {
        var brightness = WallpaperTone.Measure(Pixels((255, 255, 255, 255), (0, 0, 0, 0)));

        Assert.Equal(1, brightness!.Value, precision: 2);
    }

    [Fact]
    public void 整张透明_没有结果()
    {
        Assert.Null(WallpaperTone.Measure(Pixels((255, 255, 255, 0))));
        Assert.Null(WallpaperTone.Measure([]));
    }

    [Theory]
    [InlineData(200, 225, 240, true)]  // 海天
    [InlineData(150, 120, 105, false)] // 黄昏荒野
    [InlineData(30, 40, 70, false)]    // 夜景
    public void 亮壁纸算亮_中间和暗的都算暗(int r, int g, int b, bool expected)
    {
        var brightness = WallpaperTone.Measure(Pixels(((byte)r, (byte)g, (byte)b, 255)));

        Assert.Equal(expected, WallpaperTone.IsBright(brightness!.Value));
    }
}
