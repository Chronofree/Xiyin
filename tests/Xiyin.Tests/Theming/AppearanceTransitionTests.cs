using Xiyin.Core.Theming;

namespace Xiyin.Tests.Theming;

public sealed class AppearanceTransitionTests
{
    [Theory]
    [InlineData(ThemeMode.Light, false, false)]
    [InlineData(ThemeMode.Light, true, false)]
    [InlineData(ThemeMode.Dark, false, true)]
    [InlineData(ThemeMode.Dark, true, true)]
    [InlineData(ThemeMode.Wallpaper, false, true)]
    [InlineData(ThemeMode.Wallpaper, true, false)]
    public void 按选项和壁纸明暗算出实际深浅(ThemeMode mode, bool wallpaperIsBright, bool expected)
    {
        Assert.Equal(expected, AppearanceTransition.IsDark(mode, wallpaperIsBright));
    }
}
