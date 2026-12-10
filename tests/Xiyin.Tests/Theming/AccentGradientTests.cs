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
    public void 各种主题色_渐变一样明显(string hex)
    {
        var g = AccentGradient.For(RgbColor.TryParse(hex)!.Value);

        Assert.InRange(ColorMath.OklabDistance(g.Start, g.End), 0.10, 0.15);
    }

    [Fact]
    public void 柔光比主题色深()
    {
        Assert.True(ColorMath.RelativeLuminance(AccentGradient.For(Lavender).Glow) < ColorMath.RelativeLuminance(Lavender));
    }
}
