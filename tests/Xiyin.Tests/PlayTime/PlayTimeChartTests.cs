using Xiyin.Core.PlayTime;

namespace Xiyin.Tests.PlayTime;

public sealed class PlayTimeChartTests
{
    private static DateOnly D(int month, int day) => new(2026, month, day);

    [Fact]
    public void 一周从周一开始()
    {
        Assert.Equal(D(11, 9), PlayTimeChart.WeekStart(D(11, 15)));
        Assert.Equal(D(11, 16), PlayTimeChart.WeekStart(D(11, 16)));
    }

    [Fact]
    public void 月的范围()
    {
        Assert.Equal((D(2, 1), D(2, 28)), PlayTimeChart.RangeOf(ChartPeriod.Month, D(2, 10)));
    }

    [Fact]
    public void 翻页()
    {
        Assert.Equal(D(11, 9), PlayTimeChart.Move(ChartPeriod.Week, D(11, 16), -1));
        Assert.Equal(D(2, 28), PlayTimeChart.Move(ChartPeriod.Month, D(3, 31), -1));
    }

    [Fact]
    public void 周视图_补齐没玩的日子_标出今天和未到的日子()
    {
        var daily = new Dictionary<DateOnly, TimeSpan>
        {
            [D(11, 10)] = TimeSpan.FromHours(2),
            [D(11, 11)] = TimeSpan.FromHours(1),
        };

        var bars = PlayTimeChart.Build(daily, ChartPeriod.Week, D(11, 11), today: D(11, 11)).Bars;

        Assert.Equal(7, bars.Count);
        Assert.Equal(TimeSpan.Zero, bars[0].Duration);
        Assert.Equal(TimeSpan.FromHours(2), bars[1].Duration);
        Assert.True(bars[2].IsToday);
        Assert.False(bars[2].IsFuture);
        Assert.True(bars[3].IsFuture);
    }

    [Fact]
    public void 平均值只算到今天()
    {
        var daily = new Dictionary<DateOnly, TimeSpan>
        {
            [D(11, 10)] = TimeSpan.FromHours(2),
            [D(11, 11)] = TimeSpan.FromHours(1),
        };

        var data = PlayTimeChart.Build(daily, ChartPeriod.Week, D(11, 11), today: D(11, 11));

        Assert.Equal(TimeSpan.FromHours(1), data.Average);
    }

    [Fact]
    public void 整段已经过去_平均值按整段算()
    {
        var daily = new Dictionary<DateOnly, TimeSpan> { [D(11, 10)] = TimeSpan.FromHours(3) };

        var data = PlayTimeChart.Build(daily, ChartPeriod.Week, D(11, 11), today: D(11, 20));

        Assert.Equal(TimeSpan.FromHours(3).Ticks / 7, data.Average!.Value.Ticks);
    }

    [Fact]
    public void 整段都在今天之后_没有平均值()
    {
        var data = PlayTimeChart.Build(new Dictionary<DateOnly, TimeSpan>(), ChartPeriod.Week, D(11, 25), today: D(11, 16));

        Assert.Null(data.Average);
    }

    [Fact]
    public void 月视图_天数随月份变化()
    {
        var empty = new Dictionary<DateOnly, TimeSpan>();

        Assert.Equal(28, PlayTimeChart.Build(empty, ChartPeriod.Month, D(2, 10), D(11, 16)).Bars.Count);
        Assert.Equal(30, PlayTimeChart.Build(empty, ChartPeriod.Month, D(11, 10), D(11, 16)).Bars.Count);
    }

    [Fact]
    public void 点选_本周之后的日子能点_下一周不能点()
    {
        var selection = new ChartSelection(D(12, 21), null, D(12, 25));

        Assert.True(selection.CanOpen(D(12, 1)));
        Assert.True(selection.CanOpen(D(12, 27)));
        Assert.False(selection.CanOpen(D(12, 28)));
    }

    [Fact]
    public void 点选_只包含那一周()
    {
        var selection = new ChartSelection(D(11, 30), D(12, 1), D(12, 25));

        Assert.True(selection.Contains(D(12, 1)));
        Assert.True(selection.Contains(D(12, 6)));
        Assert.False(selection.Contains(D(12, 7)));
    }

    [Fact]
    public void 是否正显示今天_月视图还要是同一周()
    {
        Assert.True(PlayTimeChart.IsCurrent(ChartPeriod.Month, D(12, 21), today: D(12, 25)));
        Assert.False(PlayTimeChart.IsCurrent(ChartPeriod.Month, D(12, 15), today: D(12, 25)));
        Assert.False(PlayTimeChart.IsCurrent(ChartPeriod.Month, D(11, 30), today: D(12, 1)));
    }

    [Fact]
    public void 是否正显示今天_周视图跨月也算()
    {
        Assert.True(PlayTimeChart.IsCurrent(ChartPeriod.Week, D(11, 30), today: D(12, 1)));
        Assert.False(PlayTimeChart.IsCurrent(ChartPeriod.Week, D(11, 29), today: D(12, 1)));
    }

    [Theory]
    [InlineData(0, 2, 1)]
    [InlineData(0.5, 2, 1)]
    [InlineData(3.2, 4, 1)]
    [InlineData(4, 4, 1)]
    [InlineData(5, 6, 2)]
    [InlineData(9, 12, 4)]
    [InlineData(24, 24, 6)]
    public void 纵轴刻度(double longestHours, double maxHours, double stepHours)
    {
        Assert.Equal(new ChartScale(maxHours, stepHours), PlayTimeChart.Scale(TimeSpan.FromHours(longestHours)));
    }
}