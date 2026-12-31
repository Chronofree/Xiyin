using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaTextTests
{
    private static readonly TimeSpan Server = GachaRecordIds.ServerOffset;

    [Theory]
    [InlineData("100123456", "100***456")]
    [InlineData("1234567", "123*567")]
    [InlineData("12345", "1***5")]
    [InlineData("1234", "1234")]
    public void 遮掉UID中间几位(string uid, string expected)
    {
        Assert.Equal(expected, GachaText.MaskUid(uid));
    }

    [Theory]
    [InlineData("100000001", "100000002", "100***001", "100***002")]
    [InlineData("100111001", "100222001", "1001**001", "1002**001")]
    [InlineData("100001001", "100002001", "100001001", "100002001")]
    [InlineData("12345", "12445", "123*5", "124*5")]
    [InlineData("100000001", "100000001", "100***001", "100***001")]
    public void 两个UID遮住后一样时_多露几位(string first, string second, string expectedFirst, string expectedSecond)
    {
        Assert.Equal((expectedFirst, expectedSecond), GachaText.MaskUidPair(first, second));
    }

    [Fact]
    public void 数字带千位分隔()
    {
        Assert.Equal("1,234", GachaText.Count(1234));
        Assert.Equal("80", GachaText.Count(80));
    }

    [Fact]
    public void 平均值保留一位小数()
    {
        Assert.Equal("22.5", GachaText.Average(22.5));
        Assert.Equal("20.0", GachaText.Average(20));
        Assert.Equal("—", GachaText.Average(null));
    }

    [Fact]
    public void 不歪率_百分比四舍五入()
    {
        Assert.Equal("63%", GachaText.WinRate(5, 3));
        Assert.Equal("50%", GachaText.WinRate(1, 1));
        Assert.Equal("—", GachaText.WinRate(0, 0));
        Assert.Equal("不歪 5 次 · 歪 3 次", GachaText.WinRateDetail(5, 3));
    }

    [Fact]
    public void 日期范围()
    {
        var first = new DateTimeOffset(2025, 5, 23, 10, 0, 0, Server);
        var last = new DateTimeOffset(2026, 11, 17, 21, 0, 0, Server);

        Assert.Equal("2025/05/23 – 2026/11/17", GachaText.DateRange(first, last));
        Assert.Equal("2026/11/17", GachaText.DateRange(last.AddHours(-2), last));
        Assert.Equal("", GachaText.DateRange(null, null));
    }

    [Fact]
    public void 五星日期_今年只写月日()
    {
        var now = new DateTimeOffset(2026, 11, 17, 17, 0, 0, Server);

        Assert.Equal("11/02", GachaText.ShortDate(new DateTimeOffset(2026, 11, 2, 21, 30, 15, Server), now));
        Assert.Equal("2025/12/30", GachaText.ShortDate(new DateTimeOffset(2025, 12, 30, 9, 0, 0, Server), now));
    }

    [Fact]
    public void 五星悬停文字()
    {
        var record = new GachaRecord("p1", "id", 1, new DateTimeOffset(2026, 11, 2, 21, 30, 15, Server), "1203", "安可", "角色", 5, 1);

        Assert.Equal("2026/11/02 21:30:15 · 72 抽", GachaText.FiveStarTooltip(new FiveStarPull(record, 72, FiftyFiftyResult.Lost)));
    }

    [Theory]
    [InlineData(FiftyFiftyResult.Lost, "歪")]
    [InlineData(FiftyFiftyResult.Guaranteed, "保底")]
    [InlineData(FiftyFiftyResult.Won, "")]
    [InlineData(FiftyFiftyResult.None, "")]
    public void 五星标签(FiftyFiftyResult result, string expected)
    {
        Assert.Equal(expected, GachaText.ResultTag(result));
    }

    [Fact]
    public void 保底小卡的补充一行()
    {
        Assert.Equal("下次必出 UP", GachaText.PoolHint(Stats(fiveStars: 2, guaranteed: true)));
        Assert.Equal("五星 2 个", GachaText.PoolHint(Stats(fiveStars: 2, guaranteed: false)));
        Assert.Equal("暂无五星", GachaText.PoolHint(Stats(fiveStars: 0, guaranteed: false)));
    }

    [Fact]
    public void 卡池的读屏名称和距保底()
    {
        var stats = Stats(fiveStars: 2, guaranteed: true) with { SinceFiveStar = 43 };

        Assert.Equal("角色活动唤取，已垫 43 抽，80 抽保底，下次必出 UP", GachaText.PoolDescription(stats));
        Assert.Equal("距保底 37 抽", GachaText.ToPity(stats));
        Assert.Equal("距保底 0 抽", GachaText.ToPity(stats with { SinceFiveStar = 81 }));
    }

    [Theory]
    [InlineData(null, "正在查找链接")]
    [InlineData(0, "正在获取 1/13 · 角色活动唤取")]
    [InlineData(12, "正在获取 13/13 · 武器忆旅唤取")]
    [InlineData(13, "正在保存")]
    public void 拉取进度(int? completed, string expected)
    {
        Assert.Equal(expected, GachaText.Progress(completed, GachaCatalogProvider.LoadBuiltIn()));
    }

    [Fact]
    public void 记录表的时间和条数()
    {
        Assert.Equal("2026/11/12 11:16:30", GachaText.RecordTime(new DateTimeOffset(2026, 11, 12, 11, 16, 30, Server)));
        Assert.Equal("共 1,234 条", GachaText.RecordCount(1234));
    }

    private static GachaPoolStats Stats(int fiveStars, bool guaranteed) =>
        new(new GachaPool(1, "角色活动唤取", 80, 10, true), 100, fiveStars, 0, 0, 0, guaranteed, [], 0, 0, [], null, null);
}