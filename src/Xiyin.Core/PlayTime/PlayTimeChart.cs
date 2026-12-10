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