using Xiyin.Core.PlayTime;

namespace Xiyin.Tests.PlayTime;

public sealed class PlayTimeHeatmapTests
{
    private static readonly Dictionary<DateOnly, TimeSpan> Empty = [];

    private static DateOnly D(int month, int day) => new(2026, month, day);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(30, 1)]
    [InlineData(60, 2)]
    [InlineData(119, 2)]
    [InlineData(120, 3)]
    [InlineData(239, 3)]
    [InlineData(240, 4)]
    [InlineData(600, 4)]
    public void 深浅档位(int minutes, int level)
    {
        Assert.Equal(level, PlayTimeHeatmap.LevelOf(TimeSpan.FromMinutes(minutes)));
    }

    [Fact]
    public void 最近26周_按周一对齐_最后一格是今天()
    {
        var data = PlayTimeHeatmap.Build(Empty, today: D(11, 15));

        Assert.Equal(D(5, 18), data.First);
        Assert.Equal(26 * 7, data.Cells.Count);
        var last = data.Cells[^1]!;
        Assert.Equal(D(11, 15), last.Day);
        Assert.True(last.IsToday);
    }

    [Fact]
    public void 今天之后的格子为空()
    {
        var data = PlayTimeHeatmap.Build(Empty, today: D(11, 11));

        Assert.Equal(4, data.Cells.Count(c => c is null));
        Assert.Null(data.Cells[^1]);
    }

    [Fact]
    public void 格子带时长和档位()
    {
        var daily = new Dictionary<DateOnly, TimeSpan> { [D(11, 10)] = TimeSpan.FromHours(3) };

        var cell = PlayTimeHeatmap.Build(daily, today: D(11, 15)).Cells.First(c => c?.Day == D(11, 10))!;

        Assert.Equal(TimeSpan.FromHours(3), cell.Duration);
        Assert.Equal(3, cell.Level);
    }

    [Fact]
    public void 月份标在包含1日的那一列()
    {
        var months = PlayTimeHeatmap.Build(Empty, today: D(11, 15)).Months;

        Assert.Equal(new HeatmapMonth(2, 6), months[0]);
        Assert.Contains(new HeatmapMonth(23, 11), months);
    }

    [Fact]
    public void 第一列离下一个月份较远_也标上月份()
    {
        var months = PlayTimeHeatmap.MonthLabels(D(6, 8), 26);

        Assert.Equal(new HeatmapMonth(0, 6), months[0]);
        Assert.Equal(new HeatmapMonth(3, 7), months[1]);
    }

    [Fact]
    public void 只保留最后几周_月份标签重新计算()
    {
        var full = PlayTimeHeatmap.Build(Empty, today: D(11, 15), weeks: PlayTimeHeatmap.MaxWeeks);

        var last = PlayTimeHeatmap.TakeLast(full, 26);

        Assert.Equal(D(5, 18), last.First);
        Assert.Equal(26 * 7, last.Cells.Count);
        Assert.Equal(D(11, 15), last.Cells[^1]!.Day);
        Assert.Equal(PlayTimeHeatmap.Build(Empty, today: D(11, 15)).Months, last.Months);
    }

    [Fact]
    public void 保留的周数超出范围_截到有效范围()
    {
        var data = PlayTimeHeatmap.Build(Empty, today: D(11, 15));

        Assert.Same(data, PlayTimeHeatmap.TakeLast(data, 100));
        Assert.Equal(1, PlayTimeHeatmap.TakeLast(data, 0).Weeks);
    }
}