namespace Xiyin.Core.PlayTime;

public sealed record HeatCell(DateOnly Day, TimeSpan Duration, int Level, bool IsToday);

public sealed record HeatmapMonth(int Week, int Month);

// 第 w 列第 d 行（周一为 0）是 Cells[w * 7 + d]
public sealed record HeatmapData(
    DateOnly First,
    int Weeks,
    IReadOnlyList<HeatCell?> Cells,
    IReadOnlyList<HeatmapMonth> Months);

public static class PlayTimeHeatmap
{
    public const int Weeks = 26;

    // 宽窗口最多显示的周数
    public const int MaxWeeks = 104;

    // 0：没玩；1：不到 1 小时；2：1–2 小时；3：2–4 小时；4：4 小时以上
    public static int LevelOf(TimeSpan duration) =>
        duration <= TimeSpan.Zero ? 0
        : duration < TimeSpan.FromHours(1) ? 1
        : duration < TimeSpan.FromHours(2) ? 2
        : duration < TimeSpan.FromHours(4) ? 3
        : 4;

    public static HeatmapData Build(IReadOnlyDictionary<DateOnly, TimeSpan> daily, DateOnly today, int weeks = Weeks)
    {
        var first = PlayTimeChart.WeekStart(today).AddDays(-7 * (weeks - 1));
        var cells = new List<HeatCell?>(weeks * 7);
        for (var i = 0; i < weeks * 7; i++)
        {
            var day = first.AddDays(i);
            if (day > today)
            {
                cells.Add(null);
                continue;
            }

            var duration = daily.GetValueOrDefault(day);
            cells.Add(new HeatCell(day, duration, LevelOf(duration), day == today));
        }

        return new HeatmapData(first, weeks, cells, MonthLabels(first, weeks));
    }

    // 只保留最后 weeks 周，月份标签按新的第一列重新计算
    public static HeatmapData TakeLast(HeatmapData data, int weeks)
    {
        weeks = Math.Clamp(weeks, 1, data.Weeks);
        if (weeks == data.Weeks)
        {
            return data;
        }

        var skip = data.Weeks - weeks;
        var first = data.First.AddDays(7 * skip);
        return new HeatmapData(first, weeks, data.Cells.Skip(skip * 7).ToList(), MonthLabels(first, weeks));
    }

    public static IReadOnlyList<HeatmapMonth> MonthLabels(DateOnly first, int weeks)
    {
        var labels = new List<HeatmapMonth>();
        for (var week = 0; week < weeks; week++)
        {
            var monday = first.AddDays(7 * week);
            for (var i = 0; i < 7; i++)
            {
                var day = monday.AddDays(i);
                if (day.Day == 1)
                {
                    labels.Add(new HeatmapMonth(week, day.Month));
                    break;
                }
            }
        }

        if (labels.Count == 0 || labels[0].Week >= 3)
        {
            labels.Insert(0, new HeatmapMonth(0, first.Month));
        }

        return labels;
    }
}