namespace Xiyin.Core.Community;

public static class SignSchedule
{
    public static readonly TimeSpan ServerOffset = TimeSpan.FromHours(8);
    public static readonly TimeSpan WindowStart = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan WindowLength = TimeSpan.FromMinutes(25);

    public static DateOnly ServerDay(DateTimeOffset time) => DateOnly.FromDateTime(time.ToOffset(ServerOffset).DateTime);

    public static int ServerMonth(DateTimeOffset time) => time.ToOffset(ServerOffset).Month;

    // 今天没签：过了 0:05 立即签；已签：明天 0:05 之后
    public static DateTimeOffset NextRun(DateTimeOffset now, DateOnly? lastDoneDay, TimeSpan jitter)
    {
        var today = ServerDay(now);
        if (lastDoneDay is not { } done || done < today)
        {
            var start = DayStart(today) + WindowStart;
            return now >= start ? now : start + jitter;
        }

        return DayStart(today.AddDays(1)) + WindowStart + jitter;
    }

    public static TimeSpan RandomJitter(Random random) =>
        TimeSpan.FromSeconds(random.Next((int)WindowLength.TotalSeconds));

    private static DateTimeOffset DayStart(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue), ServerOffset);
}
