using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class TowerTextTests
{
    private static readonly TimeSpan Cn = TimeSpan.FromHours(8);
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("cn", Cn, "cn", "cn");
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 14, 37, 0, Cn);
    private static readonly DateTimeOffset End = new(2026, 11, 23, 4, 0, 0, Cn);

    private static TowerPeriod Period(DateTimeOffset end) => new(TowerKind.Slash, end, Now, true);

    [Fact]
    public void 本期_最新一期且还没结束()
    {
        var periods = new[] { Period(End), Period(End.AddDays(-28)) };

        Assert.True(TowerText.IsCurrent(periods, 0, Now));
        Assert.False(TowerText.IsCurrent(periods, 1, Now));
        Assert.False(TowerText.IsCurrent(periods, 0, End));
        Assert.False(TowerText.IsCurrent(Array.Empty<TowerPeriod>(), 0, Now));
    }

    [Fact]
    public void 期数标签_按本地日期_本期加标记()
    {
        Assert.Equal("11月23日结束 · 本期", TowerText.PeriodLabel(End, current: true, Zone));
        Assert.Equal("11月23日结束", TowerText.PeriodLabel(End, current: false, Zone));
    }

    [Fact]
    public void 说明_没结束时写剩余时间()
    {
        Assert.Equal("11月23日 04:00 结束 · 剩余 2 天 · 更新于 14:37", TowerText.Caption(End, Now, Now, Zone));
    }

    [Fact]
    public void 说明_已结束不写剩余_更新时间不是今天写日期()
    {
        var fetched = new DateTimeOffset(2026, 11, 22, 9, 5, 0, Cn);

        Assert.Equal("11月23日 04:00 结束 · 更新于 11月22日 09:05", TowerText.Caption(End, fetched, End.AddDays(2), Zone));
    }

    [Fact]
    public void 矩阵_稳态协议不写轮数()
    {
        var steady = new MatrixMode(0, true, 10823, 3, 4, 4, 0, Array.Empty<MatrixTeam>());
        var singular = new MatrixMode(1, true, 64769, 7, 5, 5, 2, Array.Empty<MatrixTeam>());

        Assert.Equal("首领 4/4", TowerText.MatrixMode(steady));
        Assert.Equal("第 2 轮 · 首领 5/5", TowerText.MatrixMode(singular));
    }

    [Fact]
    public void 数字和分数()
    {
        Assert.Equal("64,769", TowerText.Number(64769));
        Assert.Equal("18/24", TowerText.Stars(18, 24));
        Assert.Equal("14,870 / 9,600", TowerText.SlashScore(new SlashDifficulty(0, "禁忌海域", 14870, 9600, "", Array.Empty<SlashChallenge>())));
        Assert.Equal("上半", TowerText.Half(0));
        Assert.Equal("下半", TowerText.Half(1));
        Assert.Equal("第 3 层", TowerText.Floor(3));
    }
}
