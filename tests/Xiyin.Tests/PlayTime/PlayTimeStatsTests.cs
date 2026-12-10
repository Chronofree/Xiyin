using Xiyin.Core.PlayTime;

namespace Xiyin.Tests.PlayTime;

public sealed class PlayTimeStatsTests
{
    private static readonly TimeZoneInfo Zone =
        TimeZoneInfo.CreateCustomTimeZone("Xiyin+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8");

    private static DateTimeOffset At(int day, int hour, int minute = 0, int second = 0) =>
        new(2026, 11, day, hour, minute, second, TimeSpan.FromHours(8));

    private static PlaySession Session(DateTimeOffset start, DateTimeOffset end) =>
        new(1, start, end, false, false, true);

    [Fact]
    public void 凌晨4点前算前一天_4点起算当天()
    {
        Assert.Equal(new DateOnly(2026, 11, 15), PlayTimeStats.DayOf(At(16, 3, 59, 59), Zone));
        Assert.Equal(new DateOnly(2026, 11, 16), PlayTimeStats.DayOf(At(16, 4), Zone));
    }

    [Fact]
    public void 跨过4点的会话拆到两天()
    {
        var daily = PlayTimeStats.Daily([Session(At(16, 3), At(16, 5))], Zone);

        Assert.Equal(TimeSpan.FromHours(1), daily[new DateOnly(2026, 11, 15)]);
        Assert.Equal(TimeSpan.FromHours(1), daily[new DateOnly(2026, 11, 16)]);
    }

    [Fact]
    public void 连续玩超过一天_按天拆开()
    {
        var daily = PlayTimeStats.Daily([Session(At(15, 3), At(17, 5))], Zone);

        Assert.Equal(TimeSpan.FromHours(1), daily[new DateOnly(2026, 11, 14)]);
        Assert.Equal(TimeSpan.FromHours(24), daily[new DateOnly(2026, 11, 15)]);
        Assert.Equal(TimeSpan.FromHours(24), daily[new DateOnly(2026, 11, 16)]);
        Assert.Equal(TimeSpan.FromHours(1), daily[new DateOnly(2026, 11, 17)]);
    }

    [Fact]
    public void 不到1分钟的会话不计入()
    {
        Assert.Empty(PlayTimeStats.Daily([Session(At(16, 10), At(16, 10, 0, 59))], Zone));
    }

    [Fact]
    public void 汇总_今日_近7天_累计_上次游玩()
    {
        PlaySession[] sessions =
        [
            Session(At(9, 10), At(9, 14)),
            Session(At(10, 10), At(10, 12)),
            Session(At(16, 10), At(16, 11)),
        ];

        var summary = PlayTimeStats.Summarize(sessions, At(16, 20), Zone, isPlaying: false);

        Assert.Equal(TimeSpan.FromHours(1), summary.Today);
        Assert.Equal(TimeSpan.FromHours(3), summary.Week);
        Assert.Equal(TimeSpan.FromHours(7), summary.Total);
        Assert.Equal(At(16, 11), summary.LastPlayedAt);
        Assert.True(summary.HasRecords);
    }

    [Fact]
    public void 汇总_再往前7天的时长()
    {
        PlaySession[] sessions =
        [
            Session(At(2, 10), At(2, 12)),
            Session(At(3, 10), At(3, 11)),
            Session(At(9, 10), At(9, 14)),
        ];

        var summary = PlayTimeStats.Summarize(sessions, At(16, 20), Zone, isPlaying: false);

        Assert.Equal(TimeSpan.FromHours(5), summary.PreviousWeek);
        Assert.Equal(TimeSpan.Zero, summary.Week);
    }

    [Fact]
    public void 上次游玩不看不到1分钟的会话()
    {
        PlaySession[] sessions =
        [
            Session(At(15, 10), At(15, 11)),
            Session(At(16, 10), At(16, 10, 0, 30)),
        ];

        var summary = PlayTimeStats.Summarize(sessions, At(16, 20), Zone, isPlaying: false);

        Assert.Equal(At(15, 11), summary.LastPlayedAt);
    }

    [Fact]
    public void 没有记录()
    {
        var summary = PlayTimeStats.Summarize([], At(16, 20), Zone, isPlaying: false);

        Assert.False(summary.HasRecords);
        Assert.Equal(TimeSpan.Zero, summary.Today);
        Assert.Null(summary.LastPlayedAt);
    }

    [Fact]
    public void 第一次游玩刚开始_也算有记录()
    {
        var summary = PlayTimeStats.Summarize([], At(16, 20), Zone, isPlaying: true);

        Assert.True(summary.IsPlaying);
        Assert.True(summary.HasRecords);
    }
}