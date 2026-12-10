using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class StaminaEstimateTests
{
    private static readonly DateTimeOffset Fetched = DateTimeOffset.FromUnixTimeSeconds(1795156615);
    private static readonly DailyItem Energy = new("结晶波片", 135, 240, DateTimeOffset.FromUnixTimeSeconds(1795194406));

    [Fact]
    public void 刚取到时_和返回值一致()
    {
        Assert.Equal(135, StaminaEstimate.Current(Energy, Fetched));
    }

    [Fact]
    public void 每6分钟加1()
    {
        Assert.Equal(136, StaminaEstimate.Current(Energy, Fetched.AddMinutes(6)));
        Assert.Equal(145, StaminaEstimate.Current(Energy, Fetched.AddMinutes(60)));
    }

    [Fact]
    public void 到回满时间_满()
    {
        Assert.Equal(240, StaminaEstimate.Current(Energy, Energy.ResetAt!.Value));
        Assert.Equal(240, StaminaEstimate.Current(Energy, Energy.ResetAt!.Value.AddHours(5)));
    }

    [Fact]
    public void 没有回满时间_用返回值()
    {
        Assert.Equal(240, StaminaEstimate.Current(new DailyItem("结晶波片", 240, 240, null), Fetched.AddHours(3)));
    }

    [Fact]
    public void 时钟比取到时还早_不低于返回值()
    {
        Assert.Equal(135, StaminaEstimate.Current(Energy, Fetched.AddHours(-1)));
    }
}
