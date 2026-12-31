using Xiyin.Core.Activity;
using Xiyin.Core.Redeem;

namespace Xiyin.Tests.Redeem;

public sealed class RedeemPlannerTests
{
    // 3.5 到 4.0 的开播时间和版本更新的日子
    [Theory]
    [InlineData(6, 26, 7, 10)]
    [InlineData(8, 7, 8, 20)]
    [InlineData(9, 19, 9, 30)]
    [InlineData(11, 6, 11, 12)]
    [InlineData(12, 11, 12, 22)]
    public void 以往的前瞻都在检查的时间段内(int month, int day, int endMonth, int endDay)
    {
        var end = RedeemSamples.Time(endMonth, endDay, 4);

        Assert.Equal(RedeemStep.FindPreview, RedeemPlanner.Next(new RedeemState(), end, RedeemSamples.Time(month, day, 12)));
        Assert.Equal(RedeemStep.None, RedeemPlanner.Next(new RedeemState(), end, end - RedeemPlanner.Window - TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void 找预告_每天21点以后一次_前一天没查可以补()
    {
        var end = RedeemSamples.Time(12, 22, 4);
        var state = new RedeemState { LastCheckAt = RedeemSamples.Time(12, 7, 22) };

        Assert.Equal(RedeemStep.None, RedeemPlanner.Next(state, end, RedeemSamples.Time(12, 8, 20, 59)));
        Assert.Equal(RedeemStep.FindPreview, RedeemPlanner.Next(state, end, RedeemSamples.Time(12, 8, 21)));

        var missed = new RedeemState { LastCheckAt = RedeemSamples.Time(12, 7, 15) };
        Assert.Equal(RedeemStep.FindPreview, RedeemPlanner.Next(missed, end, RedeemSamples.Time(12, 8, 10)));
    }

    [Fact]
    public void 这个版本的前瞻已经结束_到下个版本前不再请求()
    {
        var state = new RedeemState { ReviewAt = RedeemSamples.Time(12, 11, 20, 40), LastCheckAt = RedeemSamples.Time(12, 12, 1) };

        Assert.Equal(RedeemStep.None, RedeemPlanner.Next(state, RedeemSamples.Time(12, 22, 4), RedeemSamples.Time(12, 18, 22)));

        // 没有活动数据
        Assert.Equal(RedeemStep.None, RedeemPlanner.Next(state, null, RedeemSamples.Time(12, 31, 22)));
        Assert.Equal(RedeemStep.FindPreview, RedeemPlanner.Next(state, null, RedeemSamples.Time(12, 31, 22).AddDays(10)));
    }

    [Fact]
    public void 系统时间调回去过_照常检查()
    {
        var state = new RedeemState { LastCheckAt = RedeemSamples.Time(12, 20, 22) };

        Assert.Equal(RedeemStep.FindPreview, RedeemPlanner.Next(state, RedeemSamples.Time(12, 22, 4), RedeemSamples.Time(12, 8, 22)));
    }

    [Fact]
    public void 版本结束的日子_取最多活动共同的结束日期()
    {
        ActivityPeriod Period(DateTimeOffset end) => new("活动", RedeemSamples.Time(11, 20, 10), end);
        var data = new ActivityData(
            [
                Period(RedeemSamples.Time(12, 10, 4)),
                Period(RedeemSamples.Time(12, 22, 3, 59)),
                Period(RedeemSamples.Time(12, 22, 4)),
                Period(RedeemSamples.Time(12, 30, 4)),
            ],
            [],
            RedeemSamples.Time(12, 1, 12));

        Assert.Equal(RedeemSamples.Time(12, 22, 4), RedeemPlanner.VersionEnd(data));
        Assert.Null(RedeemPlanner.VersionEnd(null));
        Assert.Null(RedeemPlanner.VersionEnd(data with { Events = [] }));
    }
}
