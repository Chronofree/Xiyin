using Xiyin.Core.Theming;

namespace Xiyin.Tests.Theming;

public sealed class ColorMathTests
{
    private static RgbColor Hex(string text) =>
        RgbColor.TryParse(text) ?? throw new ArgumentException($"测试数据写错了：{text}");

    [Fact]
    public void 白和黑的对比度是21()
    {
        var ratio = ColorMath.ContrastRatio(ColorMath.White, new RgbColor(0, 0, 0));

        // 比到小数点后 2 位
        Assert.Equal(21, ratio, precision: 2);
    }

    [Fact]
    public void 同一个颜色和自己的对比度是1()
    {
        Assert.Equal(1, ColorMath.ContrastRatio(Hex("#2BA6B5"), Hex("#2BA6B5")), precision: 2);
    }

    [Fact]
    public void 灰777和白的对比度是4点48_与公式标准值一致()
    {
        // WCAG 常用的对照值：#777777 在白底上约 4.48:1，刚好不到 4.5
        Assert.Equal(4.48, ColorMath.ContrastRatio(Hex("#777777"), ColorMath.White), precision: 2);
    }

    [Fact]
    public void 对比度与参数顺序无关()
    {
        var a = Hex("#0B6E78");
        var b = Hex("#F2F2F4");

        Assert.Equal(ColorMath.ContrastRatio(a, b), ColorMath.ContrastRatio(b, a), precision: 10);
    }

    [Theory]
    [InlineData("#F4A07F", "#1B1B1B")] // 浅珊瑚色背景 → 近黑字
    [InlineData("#5CC8D0", "#1B1B1B")] // 浅青色背景 → 近黑字
    [InlineData("#0B6E78", "#FFFFFF")] // 深青色背景 → 白字
    [InlineData("#A8492A", "#FFFFFF")] // 深珊瑚色背景 → 白字
    public void 按背景深浅选按钮文字颜色(string background, string expectedText)
    {
        Assert.Equal(Hex(expectedText), ColorMath.ChooseTextOn(Hex(background)));
    }

    [Theory]
    [InlineData("#2BA6B5")]
    [InlineData("#2ba6b5")]
    public void 能解析大写和小写的颜色(string text)
    {
        Assert.Equal<RgbColor?>(new RgbColor(0x2B, 0xA6, 0xB5), RgbColor.TryParse(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#12")]
    [InlineData("2BA6B5")]
    [InlineData("#2BA6B5FF")]
    [InlineData("#GGGGGG")]
    [InlineData("#12 456")]
    public void 格式不对_解析返回null(string? text)
    {
        Assert.Null(RgbColor.TryParse(text));
    }

    [Fact]
    public void 输出为大写_解析后再输出能还原()
    {
        Assert.Equal("#2BA6B5", new RgbColor(0x2B, 0xA6, 0xB5).ToHex());
        Assert.Equal("#0B6E78", Hex("#0b6e78").ToHex());
    }

    [Fact]
    public void 混合_0得到起点_1得到终点_一半在中间()
    {
        var black = new RgbColor(0, 0, 0);

        Assert.Equal(black, ColorMath.Mix(black, ColorMath.White, 0));
        Assert.Equal(ColorMath.White, ColorMath.Mix(black, ColorMath.White, 1));
        Assert.Equal(new RgbColor(128, 128, 128), ColorMath.Mix(black, ColorMath.White, 0.5));
    }

    [Theory]
    [InlineData("#2BA6B5")]
    [InlineData("#E07A5F")]
    [InlineData("#808080")]
    [InlineData("#FFFFFF")]
    [InlineData("#000000")]
    public void HSL来回转换_颜色不变(string hex)
    {
        var color = Hex(hex);
        var (h, s, l) = ColorMath.ToHsl(color);

        Assert.Equal(color, ColorMath.FromHsl(h, s, l));
    }

    [Theory]
    [InlineData("#2BA6B5")]
    [InlineData("#E07A5F")]
    [InlineData("#8B7BE0")]
    [InlineData("#808080")]
    [InlineData("#FFFFFF")]
    public void OKLCH来回转换_颜色不变(string hex)
    {
        var color = Hex(hex);
        var (l, c, h) = ColorMath.ToOklch(color);

        var back = ColorMath.FromOklch(l, c, h);

        Assert.InRange(Math.Abs(back.R - color.R), 0, 1);
        Assert.InRange(Math.Abs(back.G - color.G), 0, 1);
        Assert.InRange(Math.Abs(back.B - color.B), 0, 1);
    }

    [Fact]
    public void OKLCH_超出显示范围时降低彩度_不出错()
    {
        var color = ColorMath.FromOklch(0.7, 0.5, 150);

        Assert.True(ColorMath.OklabDistance(color, Hex("#00FF00")) < 0.5);
    }

    [Fact]
    public void HSL_纯红的色相是0_饱和度1_亮度一半()
    {
        var (h, s, l) = ColorMath.ToHsl(new RgbColor(255, 0, 0));

        Assert.Equal(0, h, precision: 6);
        Assert.Equal(1, s, precision: 6);
        Assert.Equal(0.5, l, precision: 6);
    }

    [Fact]
    public void 混合比例超出范围_按0到1处理()
    {
        var black = new RgbColor(0, 0, 0);

        Assert.Equal(ColorMath.White, ColorMath.Mix(black, ColorMath.White, 2));
        Assert.Equal(black, ColorMath.Mix(black, ColorMath.White, -1));
    }
}