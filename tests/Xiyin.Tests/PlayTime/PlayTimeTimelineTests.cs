using Xiyin.Core.PlayTime;

namespace Xiyin.Tests.PlayTime;

public sealed class PlayTimeTimelineTests
{
    private static readonly TimeZoneInfo Zone =
        TimeZoneInfo.CreateCustomTimeZone("Xiyin+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8");

    private static readonly DateOnly Monday = new(2026, 11, 9);

    private static DateTimeOffset At(int day, int hour, int minute = 0) =>
        new(2026, 11, day, hour, minute, 0, TimeSpan.FromHours(8));

    private static PlaySession Session(DateTimeOffset start, DateTimeOffset end) =>
        new(1, start, end, false, false, true);

    private static IReadOnlyList<TimelineRow> Build(DateTimeOffset now, PlaySession? live, params PlaySession[] sessions) =>
        PlayTimeTimeline.Build(new PlayTimeSnapshot(sessions, live, now, Zone), Monday);

    [Fact]
    public void 每周7行_今天一行有现在的位置()
    {
        var rows = Build(At(15, 20), null);

        Assert.Equal(7, rows.Count);
        Assert.True(rows[6].IsToday);
        Assert.Equal(16.0 / 24, rows[6].NowPosition!.Value, 6);
        Assert.Null(rows[0].NowPosition);
    }

    [Fact]
    public void 游玩画在对应的位置()
    {
        var session = Session(At(15, 10), At(15, 12));

        var rows = Build(At(15, 20), null, session);

        var segment = Assert.Single(rows[6].Segments);
        Assert.Equal(6.0 / 24, segment.Start, 6);
        Assert.Equal(2.0 / 24, segment.Length, 6);
        Assert.Equal(session, segment.Session);
        Assert.Equal(TimeSpan.FromHours(2), rows[6].Total);
    }

    [Fact]
    public void 跨过4点的游玩拆到两行()
    {
        var rows = Build(At(15, 20), null, Session(At(13, 3), At(13, 5)));

        var before = Assert.Single(rows[3].Segments);
        Assert.Equal(23.0 / 24, before.Start, 6);
        Assert.Equal(1.0 / 24, before.Length, 6);
        var after = Assert.Single(rows[4].Segments);
        Assert.Equal(0, after.Start, 6);
        Assert.Equal(TimeSpan.FromHours(1), rows[4].Total);
    }

    [Fact]
    public void 不到1分钟的游玩不画()
    {
        var rows = Build(At(15, 20), null, Session(At(15, 10), At(15, 10).AddSeconds(30)));

        Assert.Empty(rows[6].Segments);
    }

    [Fact]
    public void 本周以外的游玩不画()
    {
        var rows = Build(At(16, 20), null, Session(At(16, 10), At(16, 11)));

        Assert.All(rows, row => Assert.Empty(row.Segments));
    }

    [Fact]
    public void 今天之后的行标为未到()
    {
        var rows = Build(At(11, 20), null);

        Assert.Equal(4, rows.Count(r => r.IsFuture));
        Assert.False(rows[2].IsFuture);
    }

    [Fact]
    public void 点选的那天标出来()
    {
        var snapshot = new PlayTimeSnapshot([], null, At(15, 20), Zone);

        var rows = PlayTimeTimeline.Build(snapshot, Monday, selected: Monday.AddDays(2));

        Assert.Equal(Monday.AddDays(2), Assert.Single(rows, r => r.IsSelected).Day);
    }

    [Fact]
    public void 没有点选时都不标()
    {
        Assert.DoesNotContain(Build(At(15, 20), null), r => r.IsSelected);
    }

    [Fact]
    public void 正在进行的游玩标出来()
    {
        var live = new PlaySession(1, At(15, 19), At(15, 20), false, false, false);

        var rows = Build(At(15, 20), live, live);

        Assert.True(Assert.Single(rows[6].Segments).IsLive);
    }
}