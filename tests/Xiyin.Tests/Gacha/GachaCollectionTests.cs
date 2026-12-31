using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaCollectionTests
{
    private static readonly GachaCatalog Catalog = GachaCatalogProvider.LoadBuiltIn();
    private static readonly DateTimeOffset Start = new(2026, 11, 1, 12, 0, 0, GachaRecordIds.ServerOffset);

    // 维里奈是常驻五星，忌炎不是
    private const string Standard = "1503";
    private const string Limited = "1404";

    [Fact]
    public void 同一个五星在不同卡池抽到_合并次数_新的在前()
    {
        var items = Summarize(
            Record(1, 1, Standard, "维里奈"),
            Record(3, 2, Standard, "维里奈"),
            Record(3, 3, Standard, "维里奈"));

        var item = Assert.Single(items);
        Assert.Equal("维里奈", item.Name);
        Assert.Equal(new[] { 3, 2, 1 }, item.Draws.Select(d => d.Time.Day));
        Assert.Equal(new[] { "角色常驻唤取", "角色常驻唤取", "角色活动唤取" }, item.Draws.Select(d => d.PoolName));
    }

    [Fact]
    public void 按编号合并_改过名时用最近的名称()
    {
        var items = Summarize(Record(1, 1, Limited, "旧名"), Record(1, 2, Limited, "忌炎"));

        Assert.Equal("忌炎", Assert.Single(items).Name);
    }

    [Fact]
    public void 手动补的没有编号_按名称并到官方记录里()
    {
        var items = Summarize(
            Record(1, 1, GachaItems.NameOnly("忌炎", "角色", 5).ItemId, "忌炎"),
            Record(1, 2, Limited, "忌炎"));

        Assert.Equal(2, Assert.Single(items).Draws.Count);
    }

    [Fact]
    public void 次数多的在前_相同时最近抽到的在前()
    {
        var items = Summarize(
            Record(1, 1, "a", "甲"),
            Record(1, 2, "a", "甲"),
            Record(1, 3, "b", "乙"),
            Record(2, 4, "c", "丙", type: "武器"));

        Assert.Equal(new[] { "甲", "丙", "乙" }, items.Select(i => i.Name));
        Assert.Equal(new[] { false, true, false }, items.Select(i => i.IsWeapon));
    }

    [Fact]
    public void 四星和三星不出现_但算进抽数()
    {
        var items = Summarize(
            Record(1, 1, "x", "三星", rank: 3),
            Record(1, 2, "y", "四星", rank: 4),
            Record(1, 3, Limited, "忌炎"));

        var item = Assert.Single(items);
        Assert.Equal("忌炎", item.Name);
        Assert.Equal(3, Assert.Single(item.Draws).Pulls);
    }

    [Fact]
    public void 新手卡池也计入()
    {
        Assert.Single(Summarize(Record(5, 1, Standard, "维里奈")));
    }

    [Fact]
    public void 没有五星_返回空()
    {
        Assert.Empty(Summarize());
        Assert.Empty(Summarize(Record(1, 1, "y", "四星", rank: 4)));
    }

    [Fact]
    public void 悬停提示和分组说明()
    {
        var items = Summarize(
            Record(1, 1, Standard, "维里奈"),
            Record(3, 2, Standard, "维里奈"));

        Assert.Equal(
            "维里奈\n2026/11/02 · 1 抽 · 角色常驻唤取\n2026/11/01 · 1 抽 · 角色活动唤取 · 歪",
            GachaText.CollectionTooltip(items[0]));
        Assert.Equal("1 种，共抽到 2 次", GachaText.CollectionSummary(items));
    }

    private static IReadOnlyList<CollectedFiveStar> Summarize(params GachaRecord[] records) =>
        GachaCollection.Summarize(GachaStats.ComputeAll(Catalog, records));

    private static GachaRecord Record(int pool, int day, string itemId, string name, int rank = 5, string type = "角色") =>
        new("100000001", $"id{pool:D2}{day:D2}", pool, Start.AddDays(day - 1), itemId, name, type, rank, 1);
}
