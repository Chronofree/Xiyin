namespace Xiyin.Core.PlayTime;

public enum ChartPeriod
{
    Week,
    Month,
}

public sealed record ChartBar(DateOnly Day, TimeSpan Duration, bool IsToday, bool IsFuture);

public sealed record ChartScale(double MaxHours, double StepHours);

public sealed record ChartData(
    DateOnly First,
    DateOnly Last,
    IReadOnlyList<ChartBar> Bars,
    ChartScale Scale,
    TimeSpan? Average);

// 月视图里时间轴显示的那一周；Day 是点选的那天，没点过为空
public sealed record ChartSelection(DateOnly Week, DateOnly? Day, DateOnly Today)
{
    public bool Contains(DateOnly day) => PlayTimeChart.WeekStart(day) == Week;

    // 还没到的周不能打开
    public bool CanOpen(DateOnly day) => PlayTimeChart.WeekStart(day) <= Today;
}

public static class PlayTimeChart
{
    private static readonly double[] Steps = [1, 2, 4, 6, 12];

    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    public static (DateOnly First, DateOnly Last) RangeOf(ChartPeriod period, DateOnly anchor)
    {
        if (period == ChartPeriod.Week)
        {
            var monday = WeekStart(anchor);
            return (monday, monday.AddDays(6));
        }

        var first = new DateOnly(anchor.Year, anchor.Month, 1);
        return (first, first.AddMonths(1).AddDays(-1));
    }

    // 是否正显示今天：月视图下时间轴也要停在今天那一周
    public static bool IsCurrent(ChartPeriod period, DateOnly anchor, DateOnly today) =>
        RangeOf(period, anchor) == RangeOf(period, today) && WeekStart(anchor) == WeekStart(today);

    public static DateOnly Move(ChartPeriod period, DateOnly anchor, int step) =>
        period == ChartPeriod.Week ? anchor.AddDays(7 * step) : anchor.AddMonths(step);

    public static ChartData Build(
        IReadOnlyDictionary<DateOnly, TimeSpan> daily,
        ChartPeriod period,
        DateOnly anchor,
        DateOnly today)
    {
        var (first, last) = RangeOf(period, anchor);
        var bars = new List<ChartBar>();
        for (var day = first; day <= last; day = day.AddDays(1))
        {
            bars.Add(new ChartBar(day, daily.GetValueOrDefault(day), day == today, day > today));
        }

        var past = bars.Where(b => !b.IsFuture).ToList();
        TimeSpan? average = past.Count > 0
            ? TimeSpan.FromTicks(past.Sum(b => b.Duration.Ticks) / past.Count)
            : null;

        return new ChartData(first, last, bars, Scale(bars.Max(b => b.Duration)), average);
    }

    public static ChartScale Scale(TimeSpan longest)
    {
        var hours = Math.Max(longest.TotalHours, 2);
        foreach (var step in Steps)
        {
            var top = Math.Ceiling(hours / step) * step;
            if (top / step <= 4)
            {
                return new ChartScale(top, step);
            }
        }

        return new ChartScale(24, 6);
    }
}