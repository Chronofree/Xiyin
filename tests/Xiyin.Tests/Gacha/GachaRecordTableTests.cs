using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaRecordTableTests
{
    private static readonly IReadOnlySet<string> NoStandard = new HashSet<string>();

    [Fact]
    public void 从新到旧排列()
    {
        var records = Records((1, 3), (1, 4), (1, 5));

        var rows = GachaRecordTable.Build(records);

        Assert.Equal(new[] { records[2], records[1], records[0] }, rows.Select(r => r.Record));
    }

    [Fact]
    public void 第几抽_五星之后从1重新算()
    {
        var rows = GachaRecordTable.Build(Records((1, 3), (1, 3), (1, 5), (1, 3), (1, 4)));

        Assert.Equal(new[] { 2, 1, 3, 2, 1 }, rows.Select(r => r.Pity));
    }

    [Fact]
    public void 第几抽_不同卡池分开算()
    {
        var rows = GachaRecordTable.Build(Records((1, 3), (2, 3), (1, 3), (2, 5), (1, 3)));

        Assert.Equal(new[] { 3, 2, 2, 1, 1 }, rows.Select(r => r.Pity));
    }

    [Fact]
    public void 五星的第几抽和统计里的抽数一致()
    {
        var ranks = new[] { 3, 3, 4, 3, 5, 3, 3, 3, 3, 4, 3, 3, 5, 3, 5, 3, 4 };
        var records = Records(ranks.Select(r => (1, r)).ToArray());

        var fromTable = GachaRecordTable.Build(records).Where(r => r.Record.Rank == 5).Select(r => r.Pity).Reverse();
        var fromStats = GachaStats.Compute(new GachaPool(1, "池", 80, 10, false), records, NoStandard).FiveStars.Select(f => f.Pulls);

        Assert.Equal(fromStats, fromTable);
    }

    [Fact]
    public void 筛选_全部()
    {
        var rows = GachaRecordTable.Build(Records((1, 3), (2, 4), (3, 5)));

        Assert.Equal(3, GachaRecordTable.Filter(rows, GachaRecordFilter.All).Count);
    }

    [Fact]
    public void 默认筛选_不含三星_第几抽仍把三星算在内()
    {
        var rows = GachaRecordTable.Build(Records((1, 4), (1, 3), (1, 3), (1, 4)));

        var filtered = GachaRecordTable.Filter(rows, GachaRecordFilter.Default);

        Assert.Equal(new[] { 4, 1 }, filtered.Select(r => r.Pity));
    }

    [Fact]
    public void 筛选_按卡池()
    {
        var rows = GachaRecordTable.Build(Records((1, 3), (2, 4), (1, 5)));

        var filtered = GachaRecordTable.Filter(rows, GachaRecordFilter.All with { PoolType = 1 });

        Assert.All(filtered, r => Assert.Equal(1, r.Record.PoolType));
        Assert.Equal(2, filtered.Count);
    }

    [Fact]
    public void 筛选_按星级_可多选()
    {
        var rows = GachaRecordTable.Build(Records((1, 3), (1, 4), (1, 5), (1, 3)));

        var fiveAndFour = GachaRecordTable.Filter(rows, new GachaRecordFilter(null, true, true, false));
        var none = GachaRecordTable.Filter(rows, new GachaRecordFilter(null, false, false, false));

        Assert.Equal(new[] { 5, 4 }, fiveAndFour.Select(r => r.Record.Rank));
        Assert.Empty(none);
    }

    [Fact]
    public void 筛选_卡池和星级同时生效_第几抽不变()
    {
        var rows = GachaRecordTable.Build(Records((1, 3), (2, 3), (1, 3), (1, 5)));

        var filtered = GachaRecordTable.Filter(rows, new GachaRecordFilter(1, true, false, false));

        Assert.Equal(3, Assert.Single(filtered).Pity);
    }

    private static List<GachaRecord> Records(params (int Pool, int Rank)[] pulls)
    {
        var start = new DateTimeOffset(2026, 11, 1, 12, 0, 0, GachaRecordIds.ServerOffset);
        return pulls.Select((p, i) => new GachaRecord(
            "p1", $"id{i:D4}", p.Pool, start.AddSeconds(i), $"item{p.Rank}", $"物品{i}", "角色", p.Rank, 1)).ToList();
    }
}