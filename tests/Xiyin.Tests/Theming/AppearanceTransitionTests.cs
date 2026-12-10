using Xiyin.Core.Theming;

namespace Xiyin.Tests.Theming;

public sealed class AppearanceTransitionTests
{
    [Theory]
    [InlineData(ThemeMode.Light, false, false)]
    [InlineData(ThemeMode.Light, true, false)]
    [InlineData(ThemeMode.Dark, false, true)]
    [InlineData(ThemeMode.Dark, true, true)]
    [InlineData(ThemeMode.System, false, false)]
    [InlineData(ThemeMode.System, true, true)]
    public void IsDark_按选项和系统深浅算出实际深浅(ThemeMode mode, bool systemIsDark, bool expected)
    {
        Assert.Equal(expected, AppearanceTransition.IsDark(mode, systemIsDark));
    }

    [Theory]
    [InlineData(ThemeMode.System, ThemeMode.Light, false)]
    [InlineData(ThemeMode.System, ThemeMode.Dark, true)]
    [InlineData(ThemeMode.Light, ThemeMode.System, false)]
    [InlineData(ThemeMode.Dark, ThemeMode.System, true)]
    public void 实际深浅不变_不过渡(ThemeMode before, ThemeMode after, bool systemIsDark)
    {
        var kind = AppearanceTransition.Choose(new(before), new(after), systemIsDark);

        Assert.Equal(AppearanceTransitionKind.None, kind);
    }

    [Theory]
    [InlineData(ThemeMode.System, ThemeMode.Dark, false)]
    [InlineData(ThemeMode.Light, ThemeMode.Dark, false)]
    [InlineData(ThemeMode.Dark, ThemeMode.System, false)]
    [InlineData(ThemeMode.System, ThemeMode.Light, true)]
    public void 实际深浅变了_截图过渡(ThemeMode before, ThemeMode after, bool systemIsDark)
    {
        var kind = AppearanceTransition.Choose(new(before), new(after), systemIsDark);

        Assert.Equal(AppearanceTransitionKind.ThemeSnapshot, kind);
    }

    [Fact]
    public void 只换颜色_不过渡()
    {
        var before = new AppearanceOptions(ThemeMode.Dark);
        var after = before with { AccentColor = new RgbColor(0xE0, 0x7A, 0x5F) };

        Assert.Equal(AppearanceTransitionKind.None, AppearanceTransition.Choose(before, after, systemIsDark: false));
    }
}