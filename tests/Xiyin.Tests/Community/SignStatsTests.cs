using Xiyin.Core.Community;
using Xiyin.Core.Game;

namespace Xiyin.Tests.Community;

public sealed class SignStatsTests
{
    private static readonly TimeSpan Cn = TimeSpan.FromHours(8);

    private static SignStatus Status(bool signedToday, int signedDays) =>
        new(signedToday, signedDays, 1, Enumerable.Range(1, 5).Reverse().Select(d => new SignReward(d, "物品" + d, d * 10, "u" + d)).ToList());

    private static SignRecord Record(string order, string goods, int count, DateTimeOffset time, string icon = "i") =>
        new(order, goods, goods == "3" ? "星声" : "贝币", count, icon, time, 0);

    [Fact]
    public void 日历_按天排序_已签打勾_今天是下一格()
    {
        var cells = SignStats.Calendar(Status(signedToday: false, signedDays: 2));

        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, cells.Select(c => c.Day));
        Assert.Equal(new[] { true, true, false, false, false }, cells.Select(c => c.Signed));
        Assert.Equal(3, Assert.Single(cells, c => c.IsToday).Day);
        Assert.Equal(new SignCalendarCell(1, "物品1", 10, "u1", true, false), cells[0]);
    }

    [Fact]
    public void 日历_今天已签_今天是最后签的那格()
    {
        var cells = SignStats.Calendar(Status(signedToday: true, signedDays: 3));

        Assert.Equal(3, Assert.Single(cells, c => c.IsToday).Day);
        Assert.True(cells[2].Signed);
    }

    [Fact]
    public void 本月摘要()
    {
        Assert.Equal("本月已签 19 天 · 漏签 1 天", SignStats.Summary(new SignStatus(true, 19, 1, [])));
    }

    [Fact]
    public void 合计_同一物品相加_多的在前()
    {
        var time = new DateTimeOffset(2026, 11, 1, 0, 10, 0, Cn);
        var totals = SignStats.Sum([Record("a", "3", 20, time), Record("b", "2", 5000, time), Record("c", "3", 20, time)]);

        Assert.Equal(new[] { new SignItemTotal("贝币", 5000, "i"), new SignItemTotal("星声", 40, "i") }, totals);
    }

    [Fact]
    public void 合计_图标取第一个不为空的()
    {
        var time = new DateTimeOffset(2026, 11, 1, 0, 10, 0, Cn);

        var total = Assert.Single(SignStats.Sum([Record("a", "3", 20, time, ""), Record("b", "3", 20, time, "x")]));

        Assert.Equal("x", total.IconUrl);
    }

    [Fact]
    public void 按月合计_按东八区分月()
    {
        var records = new[]
        {
            Record("a", "3", 20, new DateTimeOffset(2026, 10, 31, 16, 30, 0, TimeSpan.Zero)),
            Record("b", "3", 20, new DateTimeOffset(2026, 10, 31, 15, 30, 0, TimeSpan.Zero)),
        };

        Assert.Equal(20, Assert.Single(SignStats.SumMonth(records, new SignMonth(2026, 11))).Count);
        Assert.Equal(20, Assert.Single(SignStats.SumMonth(records, new SignMonth(2026, 10))).Count);
        Assert.Empty(SignStats.SumMonth(records, new SignMonth(2026, 9)));
    }

    [Fact]
    public void 最早月份和累计说明()
    {
        SignRecord[] records =
        [
            Record("a", "3", 20, new DateTimeOffset(2026, 11, 2, 0, 10, 0, Cn)),
            Record("b", "3", 20, new DateTimeOffset(2026, 8, 30, 0, 10, 0, Cn)),
        ];

        Assert.Equal(new SignMonth(2026, 8), SignStats.FirstMonth(records));
        Assert.Equal("2026年8月起 · 2 条记录", SignStats.TotalCaption(records));
        Assert.Null(SignStats.FirstMonth([]));
        Assert.Equal("还没有记录", SignStats.TotalCaption([]));
    }

    [Fact]
    public void 月份_翻月跨年_比较_文字()
    {
        var month = new SignMonth(2026, 12);

        Assert.Equal(new SignMonth(2027, 1), month.AddMonths(1));
        Assert.Equal(new SignMonth(2026, 11), month.AddMonths(-1));
        Assert.True(month.CompareTo(new SignMonth(2027, 1)) < 0);
        Assert.Equal("2026年12月", month.Label);
        Assert.Equal(new SignMonth(2026, 12), SignMonth.Of(new DateTimeOffset(2026, 11, 30, 16, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void 主页提示_没看过的失败才提示()
    {
        var time = new DateTimeOffset(2026, 11, 21, 0, 12, 0, Cn);
        var one = new SignReport(time, [new SignFailure("甲", false, "网络连接失败")], Seen: false);
        var two = new SignReport(time, [new SignFailure("甲", false, "超时"), new SignFailure("乙", true, "登录已失效")], Seen: false);

        var notice = SignMessages.HomeNotice(one)!;
        Assert.Equal(NoticeKind.Error, notice.Kind);
        Assert.Equal("甲：网络连接失败。点击查看。", notice.Text);
        Assert.Equal("2 个角色签到失败：甲、乙。点击查看。", SignMessages.HomeNotice(two)!.Text);
        Assert.Null(SignMessages.HomeNotice(one with { Seen = true }));
        Assert.Null(SignMessages.HomeNotice(new SignReport(time, [], Seen: false)));
        Assert.Null(SignMessages.HomeNotice(null));
    }

    [Fact]
    public void 提示条_只显示今天的报告()
    {
        var time = new DateTimeOffset(2026, 11, 21, 0, 12, 0, Cn);
        var report = new SignReport(time, [new SignFailure("甲", true, "x")], Seen: true);

        var text = SignMessages.BannerText(report, time.AddHours(20))!;
        Assert.StartsWith("甲：登录已失效。", text);
        Assert.Contains("重新登录", text);
        Assert.Null(SignMessages.BannerText(report, time.AddDays(1)));
        Assert.Null(SignMessages.BannerText(null, time));
    }
}
