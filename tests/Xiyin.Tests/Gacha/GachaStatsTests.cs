using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaStatsTests
{
    private const string Standard = "1203";
    private const string Limited = "1512";

    private static readonly GachaPool CharacterEvent = new(1, "角色活动唤取", 80, 10, FiftyFifty: true);
    private static readonly GachaPool WeaponEvent = new(2, "武器活动唤取", 80, 10, FiftyFifty: false);
    private static readonly IReadOnlySet<string> StandardList = new HashSet<string> { Standard };

    [Fact]
    public void 没有记录_全是0()
    {
        var stats = GachaStats.Compute(CharacterEvent, [], StandardList);

        Assert.Equal(0, stats.Total);
        Assert.Equal(0, stats.SinceFiveStar);
        Assert.Empty(stats.FiveStars);
        Assert.Null(stats.AveragePullsPerFiveStar);
        Assert.Null(stats.FiftyFiftyWinRate);
        Assert.False(stats.NextIsGuaranteed);
    }

    [Fact]
    public void 第10抽出五星_记为10抽_之后从0算()
    {
        var stats = GachaStats.Compute(CharacterEvent, Pulls(3, 3, 3, 3, 3, 3, 3, 3, 3, 5), StandardList);

        Assert.Equal(10, Assert.Single(stats.FiveStars).Pulls);
        Assert.Equal(0, stats.SinceFiveStar);
        Assert.Equal(10, stats.Total);
    }

    [Fact]
    public void 五星之后又抽了7次_已垫7抽()
    {
        var stats = GachaStats.Compute(CharacterEvent, Pulls(5, 3, 3, 4, 3, 3, 3, 3), StandardList);

        Assert.Equal(7, stats.SinceFiveStar);
    }

    [Fact]
    public void 四星计数_五星也会重置四星保底()
    {
        var stats = GachaStats.Compute(CharacterEvent, Pulls(3, 4, 3, 3, 5, 3, 3), StandardList);

        Assert.Equal(1, stats.FourStarCount);
        Assert.Equal(2, stats.SinceFourStar);
    }

    [Fact]
    public void 歪了常驻_下一个必中()
    {
        var records = Pulls((5, Standard), (3, null), (5, Standard));

        var stats = GachaStats.Compute(CharacterEvent, records, StandardList);

        Assert.Equal(FiftyFiftyResult.Lost, stats.FiveStars[0].Result);
        Assert.Equal(FiftyFiftyResult.Guaranteed, stats.FiveStars[1].Result);
        Assert.False(stats.NextIsGuaranteed);
    }

    [Fact]
    public void 最后一个五星歪了_当前是大保底()
    {
        var stats = GachaStats.Compute(CharacterEvent, Pulls((5, Limited), (3, null), (5, Standard)), StandardList);

        Assert.Equal(FiftyFiftyResult.Won, stats.FiveStars[0].Result);
        Assert.Equal(FiftyFiftyResult.Lost, stats.FiveStars[1].Result);
        Assert.True(stats.NextIsGuaranteed);
    }

    [Fact]
    public void 不歪率_必中的不算()
    {
        var records = Pulls((5, Limited), (5, Standard), (5, Limited), (5, Limited));

        var stats = GachaStats.Compute(CharacterEvent, records, StandardList);

        Assert.Equal(2, stats.FiftyFiftyWon);
        Assert.Equal(1, stats.FiftyFiftyLost);
        Assert.Equal(2.0 / 3, stats.FiftyFiftyWinRate);
    }

    [Fact]
    public void 没有小保底的卡池_不判断歪()
    {
        var stats = GachaStats.Compute(WeaponEvent, Pulls((5, Standard), (5, Limited)), StandardList);

        Assert.All(stats.FiveStars, f => Assert.Equal(FiftyFiftyResult.None, f.Result));
        Assert.Null(stats.FiftyFiftyWinRate);
        Assert.False(stats.NextIsGuaranteed);
    }

    [Fact]
    public void 平均出金抽数()
    {
        var records = Pulls(Enumerable.Repeat(3, 9).Append(5).Concat(Enumerable.Repeat(3, 29)).Append(5).ToArray());

        Assert.Equal(20.0, GachaStats.Compute(CharacterEvent, records, StandardList).AveragePullsPerFiveStar);
    }

    [Fact]
    public void 全部统计_按卡池类型分开_按编号排序()
    {
        var catalog = new GachaCatalog([CharacterEvent, WeaponEvent], StandardList);
        var records = Pulls(3, 5).Select(r => r with { PoolType = 2 })
            .Concat(Pulls(3, 3, 3))
            .Concat(Pulls(3).Select(r => r with { PoolType = 14 }))
            .ToList();

        var all = GachaStats.ComputeAll(catalog, records);

        Assert.Equal(new[] { 1, 2, 14 }, all.Select(s => s.Pool.Type));
        Assert.Equal(3, all[0].SinceFiveStar);
        Assert.Equal(2, all[1].FiveStars[0].Pulls);
        Assert.Equal("卡池 14", all[2].Pool.Name);
    }

    [Fact]
    public void UP平均_歪掉的五星算进下一个UP()
    {
        // 10 抽出 UP；再 20 抽歪；再 10 抽必中 → UP 分别 10 抽和 30 抽
        var records = Pulls(Enumerable.Repeat<(int, string?)>((3, null), 9).Append((5, Limited))
            .Concat(Enumerable.Repeat<(int, string?)>((3, null), 19)).Append((5, Standard))
            .Concat(Enumerable.Repeat<(int, string?)>((3, null), 9)).Append((5, Limited))
            .ToArray());

        var stats = GachaStats.Compute(CharacterEvent, records, StandardList);

        Assert.Equal(new[] { 10, 30 }, stats.UpPulls);
        Assert.Equal(20.0, stats.AveragePullsPerUp);
        Assert.Equal(new[] { 10, 20, 10 }, stats.FiveStars.Select(f => f.Pulls));
    }

    [Fact]
    public void UP平均_没有小保底的卡池不算()
    {
        var stats = GachaStats.Compute(WeaponEvent, Pulls(3, 5, 3, 5), StandardList);

        Assert.Empty(stats.UpPulls);
        Assert.Null(stats.AveragePullsPerUp);
    }

    [Fact]
    public void 起止时间取第一条和最后一条()
    {
        var records = Pulls(3, 3, 5);

        var stats = GachaStats.Compute(CharacterEvent, records, StandardList);

        Assert.Equal(records[0].Time, stats.FirstTime);
        Assert.Equal(records[2].Time, stats.LastTime);
        Assert.Null(GachaStats.Compute(CharacterEvent, [], StandardList).FirstTime);
    }

    [Fact]
    public void 保底进度_按五星保底算_最多为1()
    {
        var stats = GachaStats.Compute(CharacterEvent, Pulls(Enumerable.Repeat(3, 20).ToArray()), StandardList);

        Assert.Equal(0.25, stats.PityProgress);
        Assert.Equal(1.0, stats.Fraction(95));
        Assert.Equal(0.5, stats.Fraction(40));
    }

    [Fact]
    public void 不统计第一个五星_仍然列出_平均抽数不算它()
    {
        var records = Pulls(Enumerable.Repeat(3, 4).Append(5).Concat(Enumerable.Repeat(3, 19)).Append(5).ToArray());

        var stats = GachaStats.Compute(CharacterEvent, records, StandardList, skipFirstFiveStar: true);

        Assert.Equal(2, stats.FiveStarCount);
        Assert.True(stats.FiveStars[0].Excluded);
        Assert.False(stats.FiveStars[1].Excluded);
        Assert.Equal(20.0, stats.AveragePullsPerFiveStar);
    }

    [Fact]
    public void 不统计第一个五星_只有一个时没有平均()
    {
        var stats = GachaStats.Compute(CharacterEvent, Pulls(3, 5), StandardList, skipFirstFiveStar: true);

        Assert.Null(stats.AveragePullsPerFiveStar);
        Assert.Null(stats.FiftyFiftyWinRate);
        Assert.Empty(stats.UpPulls);
    }

    [Fact]
    public void 不统计第一个五星_小保底和UP平均都不算它()
    {
        // 第一个 UP（不计入）；再 10 抽歪；再 10 抽必中 → 只计 1 次歪和 20 抽的 UP
        var records = Pulls(Enumerable.Repeat<(int, string?)>((3, null), 4).Append((5, Limited))
            .Concat(Enumerable.Repeat<(int, string?)>((3, null), 9)).Append((5, Standard))
            .Concat(Enumerable.Repeat<(int, string?)>((3, null), 9)).Append((5, Limited))
            .ToArray());

        var stats = GachaStats.Compute(CharacterEvent, records, StandardList, skipFirstFiveStar: true);

        Assert.Equal(0, stats.FiftyFiftyWon);
        Assert.Equal(1, stats.FiftyFiftyLost);
        Assert.Equal(new[] { 20 }, stats.UpPulls);
    }

    [Fact]
    public void 不统计第一个五星_第一个是歪的_下一个UP也不算()
    {
        var records = Pulls((5, Standard), (3, null), (5, Limited), (3, null), (5, Limited));

        var stats = GachaStats.Compute(CharacterEvent, records, StandardList, skipFirstFiveStar: true);

        Assert.Equal(FiftyFiftyResult.Lost, stats.FiveStars[0].Result);
        Assert.Equal(FiftyFiftyResult.Guaranteed, stats.FiveStars[1].Result);
        Assert.Equal(0, stats.FiftyFiftyLost);
        Assert.Equal(1, stats.FiftyFiftyWon);
        Assert.Equal(new[] { 2 }, stats.UpPulls);
    }

    [Fact]
    public void 全部统计_每个卡池各自不算第一个()
    {
        var catalog = new GachaCatalog([CharacterEvent, WeaponEvent], StandardList);
        var records = Pulls(3, 5, 3, 3, 5).Concat(Pulls(5, 3, 5).Select(r => r with { PoolType = 2 })).ToList();

        var all = GachaStats.ComputeAll(catalog, records, skipFirstFiveStar: _ => true);

        Assert.All(all, s => Assert.True(s.FiveStars[0].Excluded));
        Assert.Equal(3.0, all[0].AveragePullsPerFiveStar);
        Assert.Equal(2.0, all[1].AveragePullsPerFiveStar);
    }

    [Fact]
    public void 全部统计_只有打开的卡池不算第一个()
    {
        var catalog = new GachaCatalog([CharacterEvent, WeaponEvent], StandardList);
        var records = Pulls(3, 5, 3, 3, 5).Concat(Pulls(5, 3, 5).Select(r => r with { PoolType = 2 })).ToList();

        var all = GachaStats.ComputeAll(catalog, records, skipFirstFiveStar: type => type == 2);

        Assert.False(all[0].SkipsFirstFiveStar);
        Assert.False(all[0].FiveStars[0].Excluded);
        Assert.Equal(2.5, all[0].AveragePullsPerFiveStar);
        Assert.True(all[1].SkipsFirstFiveStar);
        Assert.True(all[1].FiveStars[0].Excluded);
        Assert.Equal(2.0, all[1].AveragePullsPerFiveStar);
    }


    [Fact]
    public void 合计_各卡池的总抽数和五星数相加()
    {
        var character = GachaStats.Compute(CharacterEvent, Pulls(3, 5, 3), StandardList);
        var weapon = GachaStats.Compute(WeaponEvent, Pulls(5, 5), StandardList);

        Assert.Equal(new GachaTotals(5, 3), GachaTotals.Of([character, weapon]));
        Assert.Equal(new GachaTotals(0, 0), GachaTotals.Of([]));
    }

    private static List<GachaRecord> Pulls(params int[] ranks) =>
        Pulls(ranks.Select(r => (r, (string?)null)).ToArray());

    // 按顺序生成记录，每抽间隔 1 秒
    private static List<GachaRecord> Pulls(params (int Rank, string? ItemId)[] pulls)
    {
        var start = new DateTimeOffset(2026, 11, 1, 12, 0, 0, GachaRecordIds.ServerOffset);
        return pulls.Select((p, i) => new GachaRecord(
            "p1", $"id{i:D4}", 1, start.AddSeconds(i),
            p.ItemId ?? $"item{p.Rank}", $"物品{i}", "角色", p.Rank, 1)).ToList();
    }
}