using Xiyin.Core.PlayTime;

namespace Xiyin.Tests.PlayTime;

public sealed class PlayTimeLabelTests
{
    private static readonly TimeZoneInfo Zone =
        TimeZoneInfo.CreateCustomTimeZone("Xiyin+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8");

    private static DateOnly D(int month, int day) => new(2026, month, day);

    private static DateTimeOffset At(int day, int hour, int minute = 0) =>
        new(2026, 11, day, hour, minute, 0, TimeSpan.FromHours(8));

    private static PlaySession Session(DateTimeOffset start, DateTimeOffset end) =>
        new(1, start, end, false, false, true);

    [Fact]
    public void 日期加星期()
    {
        Assert.Equal("11月16日 周一", PlayTimeText.DayLabel(D(11, 16)));
        Assert.Equal("11月15日 周日", PlayTimeText.DayLabel(D(11, 15)));
    }

    [Fact]
    public void 短日期加星期()
    {
        Assert.Equal("11/16 周一", PlayTimeText.ShortDayLabel(D(11, 16)));
    }

    [Fact]
    public void 柱子的悬停提示()
    {
        Assert.Equal("11月15日 周日 · 没有游玩", PlayTimeText.DayTooltip(D(11, 15), TimeSpan.Zero));
        Assert.Equal("11月15日 周日 · 2 小时 15 分", PlayTimeText.DayTooltip(D(11, 15), TimeSpan.FromMinutes(135)));
    }

    [Fact]
    public void 游玩时段()
    {
        Assert.Equal("21:30 – 23:45", PlayTimeText.TimeRange(Session(At(15, 21, 30), At(15, 23, 45)), Zone, false));
        Assert.Equal("23:30 – 次日 01:10", PlayTimeText.TimeRange(Session(At(15, 23, 30), At(16, 1, 10)), Zone, false));
        Assert.Equal("22:00 – 11月17日 02:00", PlayTimeText.TimeRange(Session(At(15, 22), At(17, 2)), Zone, false));
        Assert.Equal("21:30 – 现在", PlayTimeText.TimeRange(Session(At(15, 21, 30), At(15, 22)), Zone, true));
    }

    [Fact]
    public void 游玩的悬停提示()
    {
        Assert.Equal("21:30 – 23:45 · 2 小时 15 分",
            PlayTimeText.SessionTooltip(Session(At(15, 21, 30), At(15, 23, 45)), Zone, false));
    }

    [Theory]
    [InlineData(750, 624, "比上周多 2.1 小时")]
    [InlineData(60, 105, "比上周少 45 分钟")]
    [InlineData(60, 60, "与上周持平")]
    [InlineData(0, 0, "与上周持平")]
    public void 与上周比较(int currentMinutes, int previousMinutes, string expected)
    {
        Assert.Equal(expected,
            PlayTimeText.Comparison(TimeSpan.FromMinutes(currentMinutes), TimeSpan.FromMinutes(previousMinutes)));
    }

    [Fact]
    public void 时间段标题()
    {
        Assert.Equal("11月9日 – 15日", PlayTimeText.Range(ChartPeriod.Week, D(11, 9), D(11, 15)));
        Assert.Equal("10月26日 – 11月1日", PlayTimeText.Range(ChartPeriod.Week, D(10, 26), D(11, 1)));
        Assert.Equal("2025年12月29日 – 2026年1月4日",
            PlayTimeText.Range(ChartPeriod.Week, new DateOnly(2025, 12, 29), new DateOnly(2026, 1, 4)));
        Assert.Equal("2026年11月", PlayTimeText.Range(ChartPeriod.Month, D(11, 1), D(11, 30)));
    }
}