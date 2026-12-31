using Xiyin.Core.Theming;

namespace Xiyin.Tests.Theming;

public sealed class AccentGradientTests
{
    private static readonly RgbColor Lavender = new(0x89, 0x8A, 0xD2);

    // 两个色相的差，-180～180
    private static double HueDiff(double a, double b) => ((a - b) % 360 + 540) % 360 - 180;

    [Fact]
    public void 起点比终点亮()
    {
        var g = AccentGradient.For(Lavender);

        Assert.True(ColorMath.RelativeLuminance(g.Start) > ColorMath.RelativeLuminance(g.End));
    }

    [Fact]
    public void 两端色相分在主题色两侧()
    {
        var h = ColorMath.ToOklch(Lavender).H;
        var g = AccentGradient.For(Lavender);

        Assert.InRange(HueDiff(ColorMath.ToOklch(g.Start).H, h), -20, -8);
        Assert.InRange(HueDiff(ColorMath.ToOklch(g.End).H, h), 8, 20);
    }

    [Theory]
    [InlineData("#898AD2")] // 壁纸取色
    [InlineData("#5CC8D0")] // 默认青
    [InlineData("#2BA6B5")] // 潮青
    [InlineData("#E07A5F")] // 珊瑚
    [InlineData("#8B7BE0")] // 紫藤
    [InlineData("#5FA36A")] // 苔绿
    [InlineData("#0B6E78")] // 默认青（浅色主题）
    public void 各种主题色_渐变一样明显(string hex)
    {
        var g = AccentGradient.For(RgbColor.TryParse(hex)!.Value);

        Assert.InRange(ColorMath.OklabDistance(g.Start, g.End), 0.12, 0.16);
    }

    [Theory]
    [InlineData("#898AD2")]
    [InlineData("#5CC8D0")]
    [InlineData("#2BA6B5")]
    [InlineData("#E07A5F")]
    [InlineData("#8B7BE0")]
    [InlineData("#5FA36A")]
    [InlineData("#0B6E78")]
    public void 渐变两端_文字都看得清(string hex)
    {
        var accent = RgbColor.TryParse(hex)!.Value;
        var text = ColorMath.ChooseTextOn(accent);
        var g = AccentGradient.For(accent);

        Assert.True(ColorMath.ContrastRatio(g.Start, text) >= 3.8);
        Assert.True(ColorMath.ContrastRatio(g.End, text) >= 3.8);
    }

    [Theory]
    [InlineData("#898AD2")]
    [InlineData("#5CC8D0")]
    [InlineData("#2BA6B5")]
    [InlineData("#E07A5F")]
    [InlineData("#8B7BE0")]
    [InlineData("#5FA36A")]
    [InlineData("#0B6E78")]
    [InlineData("#F6D98A")] // 浅黄
    public void 星环_和按钮分得清_深浅跟着文字(string hex)
    {
        var accent = RgbColor.TryParse(hex)!.Value;
        var text = ColorMath.ChooseTextOn(accent);
        var g = AccentGradient.For(accent);

        Assert.True(ColorMath.ContrastRatio(g.End, g.Ring) >= 2.4);
        Assert.Equal(text == ColorMath.White, g.Ring == ColorMath.White);
    }

    [Fact]
    public void 柔光比主题色深()
    {
        Assert.True(ColorMath.RelativeLuminance(AccentGradient.For(Lavender).Glow) < ColorMath.RelativeLuminance(Lavender));
    }
}
