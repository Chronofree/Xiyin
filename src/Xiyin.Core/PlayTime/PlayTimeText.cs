namespace Xiyin.Core.PlayTime;

public static class PlayTimeText
{
    public const string NoRecord = "暂无记录";

    private static readonly string[] WeekdayNames = ["周日", "周一", "周二", "周三", "周四", "周五", "周六"];

    public static string Duration(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
        {
            return "0 分钟";
        }

        if (duration < TimeSpan.FromMinutes(1))
        {
            return "不到 1 分钟";
        }

        var hours = (int)duration.TotalHours;
        var minutes = duration.Minutes;
        return hours == 0 ? $"{minutes} 分钟"
            : minutes == 0 ? $"{hours} 小时"
            : $"{hours} 小时 {minutes} 分";
    }

    // 1 小时以上按小时显示，保留一位小数（舍去）；100 小时以上只显示整数
    public static string Short(TimeSpan duration)
    {
        if (duration < TimeSpan.FromHours(1))
        {
            return Duration(duration);
        }

        var tenths = duration.Ticks / (TimeSpan.TicksPerHour / 10);
        if (tenths >= 1000 || tenths % 10 == 0)
        {
            return $"{tenths / 10} 小时";
        }

        return $"{tenths / 10}.{tenths % 10} 小时";
    }

    public static string Duration(PlayTimeSummary summary, TimeSpan duration) =>
        summary.HasRecords ? Duration(duration) : NoRecord;

    public static string Short(PlayTimeSummary summary, TimeSpan duration) =>
        summary.HasRecords ? Short(duration) : NoRecord;

    public static string LastPlayed(PlayTimeSummary summary, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (summary.IsPlaying)
        {
            return "正在游玩";
        }

        if (summary.LastPlayedAt is not { } lastPlayed)
        {
            return NoRecord;
        }

        var last = TimeZoneInfo.ConvertTime(lastPlayed, zone);
        var current = TimeZoneInfo.ConvertTime(now, zone);
        return (current.Date - last.Date).Days switch
        {
            0 => $"今天 {last:HH:mm}",
            1 => $"昨天 {last:HH:mm}",
            _ when last.Year == current.Year => $"{last.Month}月{last.Day}日",
            _ => $"{last.Year}年{last.Month}月{last.Day}日",
        };
    }

    public static string Weekday(DateOnly day) => WeekdayNames[(int)day.DayOfWeek];

    public static string DayLabel(DateOnly day) => $"{day.Month}月{day.Day}日 {Weekday(day)}";

    public static string ShortDayLabel(DateOnly day) => $"{day.Month}/{day.Day} {Weekday(day)}";

    public static string DayTooltip(DateOnly day, TimeSpan duration) =>
        $"{DayLabel(day)} · {(duration > TimeSpan.Zero ? Duration(duration) : "没有游玩")}";

    // 结束在第二天写“次日”，更晚写日期；正在进行写“现在”
    public static string TimeRange(PlaySession session, TimeZoneInfo zone, bool isLive)
    {
        var start = TimeZoneInfo.ConvertTime(session.StartedAt, zone);
        if (isLive)
        {
            return $"{start:HH:mm} – 现在";
        }

        var end = TimeZoneInfo.ConvertTime(session.EndedAt, zone);
        var endText = (end.Date - start.Date).Days switch
        {
            0 => $"{end:HH:mm}",
            1 => $"次日 {end:HH:mm}",
            _ => $"{end.Month}月{end.Day}日 {end:HH:mm}",
        };
        return $"{start:HH:mm} – {endText}";
    }

    public static string SessionTooltip(PlaySession session, TimeZoneInfo zone, bool isLive) =>
        $"{TimeRange(session, zone, isLive)} · {Duration(session.Duration)}";

    // 近 7 天与再往前 7 天比较
    public static string Comparison(TimeSpan current, TimeSpan previous)
    {
        var difference = current - previous;
        if (difference.Duration() < TimeSpan.FromMinutes(1))
        {
            return "与上周持平";
        }

        return difference > TimeSpan.Zero
            ? $"比上周多 {Short(difference)}"
            : $"比上周少 {Short(difference.Negate())}";
    }

    public static string Range(ChartPeriod period, DateOnly first, DateOnly last)
    {
        if (period == ChartPeriod.Month)
        {
            return $"{first.Year}年{first.Month}月";
        }

        if (first.Year != last.Year)
        {
            return $"{first.Year}年{first.Month}月{first.Day}日 – {last.Year}年{last.Month}月{last.Day}日";
        }

        return first.Month == last.Month
            ? $"{first.Month}月{first.Day}日 – {last.Day}日"
            : $"{first.Month}月{first.Day}日 – {last.Month}月{last.Day}日";
    }
}