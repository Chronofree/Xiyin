using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class BriefingTextTests
{
    private static readonly TimeSpan Cn = TimeSpan.FromHours(8);
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("cn", Cn, "cn", "cn");
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 14, 37, 0, Cn);

    private static BriefingRecord Record(DateTimeOffset? closed) =>
        new(BriefingKind.Week, 202647, "11月16日~11月22日", Now, closed, "{}");

    [Fact]
    public void 期数_进行中的加标记()
    {
        Assert.Equal("11月16日~11月22日 · 进行中", BriefingText.PeriodLabel(Record(null)));
        Assert.Equal("11月16日~11月22日", BriefingText.PeriodLabel(Record(Now)));
    }

    [Fact]
    public void 说明_进行中写统计到昨天()
    {
        Assert.Equal("统计到昨天 · 更新于 14:37", BriefingText.Caption(Record(null), Now, Zone));
        Assert.Equal("更新于 11月21日 14:37", BriefingText.Caption(Record(Now), Now.AddDays(1), Zone));
    }

    [Theory]
    [InlineData("11%", "比上期 +11%")]
    [InlineData("-5%", "比上期 -5%")]
    [InlineData("", "")]
    public void 比上期(string increase, string expected)
    {
        Assert.Equal(expected, BriefingText.Increase(increase));
    }

    [Fact]
    public void 数字_简称_比例()
    {
        Assert.Equal("4,358,986", BriefingText.Number(4358986));
        Assert.Equal("浮金·铸潮", BriefingText.ShortName(4));
        Assert.Equal("", BriefingText.ShortName(9));
        Assert.Equal(50.0, BriefingText.Percent(5, 10));
        Assert.Equal(0.0, BriefingText.Percent(5, 0));
    }
}
