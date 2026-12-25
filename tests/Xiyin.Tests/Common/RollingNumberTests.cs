using Xiyin.Core.Common;

namespace Xiyin.Tests.Common;

public sealed class RollingNumberTests
{
    [Theory]
    [InlineData("412", "186")]
    [InlineData("1,234", "80")]
    [InlineData("54.3", "68.7")]
    [InlineData("50%", "100%")]
    public void 从旧值开始到新值结束(string from, string to)
    {
        var number = RollingNumber.Between(from, to);

        Assert.NotNull(number);
        Assert.Equal(from, number.At(0));
        Assert.Equal(to, number.At(1));
    }

    [Fact]
    public void 中间的数先快后慢()
    {
        var number = RollingNumber.Between("0", "1,000");

        Assert.NotNull(number);
        Assert.Equal("875", number.At(0.5));
    }

    [Fact]
    public void 小数位数按新值的写法()
    {
        var number = RollingNumber.Between("10", "20.0");

        Assert.NotNull(number);
        Assert.Equal("18.8", number.At(0.5));
    }

    [Fact]
    public void 超出范围时停在两端()
    {
        var number = RollingNumber.Between("10", "20");

        Assert.NotNull(number);
        Assert.Equal("10", number.At(-1));
        Assert.Equal("20", number.At(2));
    }

    [Theory]
    [InlineData("—", "412")]
    [InlineData("412", "—")]
    [InlineData("", "412")]
    [InlineData("50", "50%")]
    [InlineData("412", "412")]
    [InlineData("%", "50%")]
    public void 不能滚动时返回空(string from, string to)
    {
        Assert.Null(RollingNumber.Between(from, to));
    }
}
