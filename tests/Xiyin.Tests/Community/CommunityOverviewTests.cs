using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class CommunityOverviewTests
{
    // 2026-11-20 14:36:55（UTC+8），与样例数据取到的时间相同
    private static readonly DateTimeOffset Fetched = DateTimeOffset.FromUnixTimeSeconds(1795156615);
    private static readonly TimeZoneInfo China = TimeZoneInfo.CreateCustomTimeZone("UTC+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8");

    private static DailyData Daily => GameDataParser.ReadDaily(GameDataSamples.Daily)!;

    [Fact]
    public void 主要数字()
    {
        var main = CommunityOverview.Build(Daily, Fetched).Main;

        Assert.Equal(
            new[]
            {
                new OverviewTile("结晶波片", "135/240", "约 10 小时后回满", Icon: OverviewIcon.Stamina),
                new OverviewTile("结晶单质", "114/480", Icon: OverviewIcon.StoredStamina),
                new OverviewTile("活跃度", "0/100", Icon: OverviewIcon.Liveness),
                new OverviewTile("电台", "70 级", "本周 0/12000", Icon: OverviewIcon.Radio),
            },
            main);
    }

    [Fact]
    public void 没有图片地址时_只有主要数字有图标()
    {
        var sections = CommunityOverview.Build(Daily, Fetched);

        Assert.All(sections.Main, tile => Assert.True(tile.HasIcon));
        Assert.All(sections.Weekly, tile => Assert.False(tile.HasIcon));
        Assert.All(sections.Towers, tile => Assert.False(tile.HasIcon));
    }

    [Fact]
    public void 图片地址_各项用自己的()
    {
        const string energy = "https://example.com/energy.png";
        const string weekly = "https://example.com/weekly.png";
        const string tower = "https://example.com/tower.png";
        var daily = Daily;
        daily = daily with
        {
            Energy = daily.Energy! with { ImageUrl = energy },
            Weekly = daily.Weekly! with { ImageUrl = weekly },
            Tower = daily.Tower! with { ImageUrl = tower },
        };

        var sections = CommunityOverview.Build(daily, Fetched);

        Assert.Equal(energy, sections.Main[0].ImageUrl);
        Assert.Equal(weekly, sections.Weekly[0].ImageUrl);
        Assert.True(sections.Weekly[0].HasIcon);
        Assert.Equal(tower, sections.Towers[0].ImageUrl);
        Assert.Null(sections.Main[1].ImageUrl);
    }

    [Fact]
    public void 体力按时间推算()
    {
        var main = CommunityOverview.Build(Daily, Fetched.AddHours(1)).Main;

        Assert.Equal("145/240", main[0].Value);
    }

    [Fact]
    public void 本周_用返回的名称_没有重置时间时不写剩余()
    {
        var weekly = CommunityOverview.Build(Daily, Fetched).Weekly;

        Assert.Equal(
            new[]
            {
                new OverviewTile("战歌重奏", "0/3"),
                new OverviewTile("千道门扉的异想", "0/6000"),
                new OverviewTile("周度游历", "0/6000"),
            },
            weekly);
    }

    [Fact]
    public void 深塔_固定名称_剩余时间_完整名称放提示()
    {
        var towers = CommunityOverview.Build(Daily, Fetched).Towers;

        Assert.Equal(
            new[]
            {
                new OverviewTile("逆境深塔", "36/36", "剩余 16 天", "逆境深塔·深境区"),
                new OverviewTile("终焉矩阵", "10823", "剩余 31 天", "终焉矩阵-奇点扩张"),
                new OverviewTile("冥歌海墟", "3/3", "剩余 2 天", "冥歌海墟·再生-湍渊"),
            },
            towers);
    }

    [Fact]
    public void 缺少的项目不显示()
    {
        var daily = new DailyData(Fetched, null, null, null, null, null, null, null, null, null, null, null);

        var sections = CommunityOverview.Build(daily, Fetched);

        Assert.Empty(sections.Main);
        Assert.Empty(sections.Weekly);
        Assert.Empty(sections.Towers);
    }

    [Fact]
    public void 宝箱_奇藏箱在前()
    {
        var boxes = CommunityOverview.Boxes(GameDataParser.ReadBase(GameDataSamples.Base)!);

        Assert.Equal(7, boxes.Count);
        Assert.Equal(new OverviewTile("朴素奇藏箱", "839"), boxes[0]);
        Assert.Equal(new OverviewTile("潮汐之遗·金", "175"), boxes[6]);
    }

    [Fact]
    public void 体力提示()
    {
        var energy = new DailyItem("结晶波片", 200, 240, Fetched.AddMinutes(25));

        Assert.Equal("约 25 分钟后回满", CommunityOverview.StaminaHint(energy, 236, Fetched));
        Assert.Equal("约 1 分钟后回满", CommunityOverview.StaminaHint(energy, 239, Fetched.AddMinutes(24.5)));
        Assert.Equal("已回满", CommunityOverview.StaminaHint(energy, 240, Fetched));
        Assert.Equal("已回满", CommunityOverview.StaminaHint(energy, 239, Fetched.AddMinutes(30)));
        Assert.Equal("", CommunityOverview.StaminaHint(energy with { ResetAt = null }, 200, Fetched));
        Assert.Equal("约 2 小时后回满", CommunityOverview.StaminaHint(energy with { ResetAt = Fetched.AddMinutes(140) }, 200, Fetched));
    }

    [Fact]
    public void 主页体力_推算后加回满时间()
    {
        var energy = Daily.Energy!;

        Assert.Equal("135/240 · 10 小时后满", CommunityOverview.HomeStamina(energy, Fetched));
        Assert.Equal("145/240 · 9 小时后满", CommunityOverview.HomeStamina(energy, Fetched.AddHours(1)));
        Assert.Equal("240/240 · 已满", CommunityOverview.HomeStamina(energy, energy.ResetAt!.Value));
    }

    [Fact]
    public void 主页体力_不到1小时写分钟_没有回满时间只写数字()
    {
        var energy = new DailyItem("结晶波片", 236, 240, Fetched.AddMinutes(24));

        Assert.Equal("236/240 · 24 分钟后满", CommunityOverview.HomeStamina(energy, Fetched));
        Assert.Equal("200/240", CommunityOverview.HomeStamina(energy with { Current = 200, ResetAt = null }, Fetched));
    }

    [Fact]
    public void 剩余时间()
    {
        Assert.Equal("剩余 1 天", CommunityOverview.Remaining(Fetched.AddHours(47), Fetched));
        Assert.Equal("剩余 23 小时", CommunityOverview.Remaining(Fetched.AddHours(23.9), Fetched));
        Assert.Equal("剩余 5 分钟", CommunityOverview.Remaining(Fetched.AddMinutes(4.2), Fetched));
        Assert.Equal("", CommunityOverview.Remaining(Fetched, Fetched));
        Assert.Equal("", CommunityOverview.Remaining(null, Fetched));
    }

    [Fact]
    public void 更新时间_今天只写时刻_其他日子写日期()
    {
        var now = new DateTimeOffset(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);

        Assert.Equal("更新于 14:37", CommunityOverview.UpdatedText(new DateTimeOffset(2026, 11, 20, 6, 37, 0, TimeSpan.Zero), now, China));
        Assert.Equal("更新于 00:30", CommunityOverview.UpdatedText(new DateTimeOffset(2026, 11, 19, 16, 30, 0, TimeSpan.Zero), now, China));
        Assert.Equal("更新于 11月19日 14:37", CommunityOverview.UpdatedText(new DateTimeOffset(2026, 11, 19, 6, 37, 0, TimeSpan.Zero), now, China));
    }

    [Fact]
    public void 账号名称_UID打码()
    {
        var account = new CommunityAccount(1, "u1", "100123456", "漂泊者", true, true, false, Fetched);

        Assert.Equal("漂泊者 · UID 100***456", CommunityOverview.AccountLabel(account));
    }
}
