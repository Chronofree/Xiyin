using Xiyin.Core.Theming;

namespace Xiyin.Tests.Theming;

public sealed class AccentResolverTests
{
    private static readonly RgbColor Coral = new(0xE0, 0x7A, 0x5F);

    private static readonly RgbColor WallpaperBlue = new(0x1E, 0x3A, 0x8A);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 有自定义色_不论深浅_都用自定义色(bool dark)
    {
        Assert.Equal(Coral, AccentResolver.Resolve(Coral, WallpaperBlue, dark));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 跟随壁纸_用按深浅调整后的壁纸色(bool dark)
    {
        var expected = AccentExtractor.AdjustForTheme(WallpaperBlue, dark);

        Assert.Equal(expected, AccentResolver.Resolve(null, WallpaperBlue, dark));
    }

    [Fact]
    public void 没取到壁纸色_用默认青色()
    {
        Assert.Equal(AccentResolver.DefaultDark, AccentResolver.Resolve(null, null, dark: true));
        Assert.Equal(AccentResolver.DefaultLight, AccentResolver.Resolve(null, null, dark: false));
    }
}
