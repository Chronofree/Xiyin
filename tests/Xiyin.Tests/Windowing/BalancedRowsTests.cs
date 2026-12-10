using Xiyin.Core.Windowing;

namespace Xiyin.Tests.Windowing;

public sealed class BalancedRowsTests
{
    private const double Width = 1208;
    private const double Min = 196;
    private const double Gap = 12;

    [Theory]
    [InlineData(5, new[] { 5 })]
    [InlineData(6, new[] { 3, 3 })]
    [InlineData(7, new[] { 4, 3 })]
    [InlineData(8, new[] { 4, 4 })]
    [InlineData(11, new[] { 4, 4, 3 })]
    [InlineData(13, new[] { 5, 4, 4 })]
    public void 平均分行_多的在前(int count, int[] expected)
    {
        Assert.Equal(expected, BalancedRows.Split(count, Width, Min, Gap));
    }

    [Fact]
    public void 窗口够宽时排成一行()
    {
        Assert.Equal(new[] { 7 }, BalancedRows.Split(7, 1600, Min, Gap));
    }

    [Fact]
    public void 窄到放不下一张_每行一张()
    {
        Assert.Equal(new[] { 1, 1, 1 }, BalancedRows.Split(3, 100, Min, Gap));
    }

    [Fact]
    public void 没有卡片_没有行()
    {
        Assert.Empty(BalancedRows.Split(0, Width, Min, Gap));
    }

    [Fact]
    public void 宽度不确定时排成一行()
    {
        Assert.Equal(new[] { 4 }, BalancedRows.Split(4, double.PositiveInfinity, Min, Gap));
    }

    [Fact]
    public void 每张宽度_扣掉间距后平分()
    {
        Assert.Equal(293, BalancedRows.ItemWidth(4, Width, Gap));
        Assert.Equal(394.67, BalancedRows.ItemWidth(3, Width, Gap), 2);
    }
}