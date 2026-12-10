namespace Xiyin.Core.PlayTime;

public sealed record PlayTimeSummary(
    TimeSpan Today,
    TimeSpan Week,
    TimeSpan Total,
    DateTimeOffset? LastPlayedAt,
    bool IsPlaying,
    bool HasRecords,
    TimeSpan PreviousWeek = default);

public static class PlayTimeStats
{
    // 本地时间 4 点为一天的开始，与游戏每日刷新一致
    public static readonly TimeSpan DayStart = TimeSpan.FromHours(4);

    // 短于 1 分钟的会话不计入统计
    public static readonly TimeSpan MinimumSession = TimeSpan.FromMinutes(1);

    public static DateOnly DayOf(DateTimeOffset time, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(time, zone);
        return DateOnly.FromDateTime(local.DateTime - DayStart);
    }

    public static DateTimeOffset StartOf(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue) + DayStart;
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    // 每天的时长；跨过一天开始时间的会话拆到两天
    public static IReadOnlyDictionary<DateOnly, TimeSpan> Daily(IEnumerable<PlaySession> sessions, TimeZoneInfo zone)
    {
        var result = new Dictionary<DateOnly, TimeSpan>();
        foreach (var session in sessions)
        {
            if (session.Duration < MinimumSession)
            {
                continue;
            }

            var start = session.StartedAt;
            while (start < session.EndedAt)
            {
                var day = DayOf(start, zone);
                var nextDay = StartOf(day.AddDays(1), zone);
                var end = nextDay < session.EndedAt ? nextDay : session.EndedAt;
                result[day] = result.GetValueOrDefault(day) + (end - start);
                start = end;
            }
        }

        return result;
    }

    // 今日、近 7 天（今天和前 6 天）、再往前 7 天、累计、上次游玩
    public static PlayTimeSummary Summarize(
        IEnumerable<PlaySession> sessions,
        DateTimeOffset now,
        TimeZoneInfo zone,
        bool isPlaying)
    {
        var counted = sessions.Where(s => s.Duration >= MinimumSession).ToList();
        var daily = Daily(counted, zone);
        var today = DayOf(now, zone);

        var week = TimeSpan.Zero;
        var previousWeek = TimeSpan.Zero;
        for (var i = 0; i < 14; i++)
        {
            var duration = daily.GetValueOrDefault(today.AddDays(-i));
            if (i < 7)
            {
                week += duration;
            }
            else
            {
                previousWeek += duration;
            }
        }

        var total = daily.Values.Aggregate(TimeSpan.Zero, (sum, value) => sum + value);
        DateTimeOffset? last = counted.Count > 0 ? counted.Max(s => s.EndedAt) : null;

        return new PlayTimeSummary(
            daily.GetValueOrDefault(today),
            week,
            total,
            last,
            isPlaying,
            counted.Count > 0 || isPlaying,
            previousWeek);
    }
}