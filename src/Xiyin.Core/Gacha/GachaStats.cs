namespace Xiyin.Core.Gacha;

public enum FiftyFiftyResult
{
    None,

    Won,

    Lost,

    Guaranteed,
}

// Excluded：记录开始前的抽数不知道，不计入平均和胜率
public sealed record FiveStarPull(GachaRecord Record, int Pulls, FiftyFiftyResult Result, bool Excluded = false);

public sealed record GachaPoolStats(
    GachaPool Pool,
    int Total,
    int FiveStarCount,
    int FourStarCount,
    int SinceFiveStar,
    int SinceFourStar,
    bool NextIsGuaranteed,
    IReadOnlyList<FiveStarPull> FiveStars,
    int FiftyFiftyWon,
    int FiftyFiftyLost,
    IReadOnlyList<int> UpPulls,
    DateTimeOffset? FirstTime,
    DateTimeOffset? LastTime,
    bool SkipsFirstFiveStar = false)
{
    public double? AveragePullsPerFiveStar =>
        FiveStars.Where(f => !f.Excluded).Select(f => f.Pulls).ToList() is { Count: > 0 } pulls ? pulls.Average() : null;

    public double? AveragePullsPerUp =>
        UpPulls.Count == 0 ? null : UpPulls.Average();

    public double? FiftyFiftyWinRate =>
        FiftyFiftyWon + FiftyFiftyLost == 0 ? null : (double)FiftyFiftyWon / (FiftyFiftyWon + FiftyFiftyLost);

    public double Fraction(int pulls) => Math.Clamp((double)pulls / Pool.FiveStarPity, 0, 1);

    public double PityProgress => Fraction(SinceFiveStar);
}

public static class GachaStats
{
    // skipFirstFiveStar：每个卡池第一个五星不计入平均抽数、小保底胜率和 UP 平均
    public static GachaPoolStats Compute(
        GachaPool pool,
        IReadOnlyList<GachaRecord> records,
        IReadOnlySet<string> standardFiveStars,
        bool skipFirstFiveStar = false)
    {
        var fiveStars = new List<FiveStarPull>();
        var upPulls = new List<int>();
        var sinceFive = 0;
        var sinceFour = 0;
        var sinceUp = 0;
        var fourStars = 0;
        var guaranteed = false;
        var won = 0;
        var lost = 0;
        var upUnknown = skipFirstFiveStar;

        foreach (var record in records)
        {
            sinceFive++;
            sinceFour++;
            sinceUp++;

            if (record.Rank >= 4)
            {
                sinceFour = 0;
            }

            if (record.Rank == 4)
            {
                fourStars++;
            }

            if (record.Rank < 5)
            {
                continue;
            }

            var excluded = skipFirstFiveStar && fiveStars.Count == 0;
            var result = FiftyFiftyResult.None;
            if (pool.FiftyFifty)
            {
                if (guaranteed)
                {
                    result = FiftyFiftyResult.Guaranteed;
                    guaranteed = false;
                }
                else if (standardFiveStars.Contains(record.ItemId))
                {
                    result = FiftyFiftyResult.Lost;
                    guaranteed = true;
                    lost += excluded ? 0 : 1;
                }
                else
                {
                    result = FiftyFiftyResult.Won;
                    won += excluded ? 0 : 1;
                }

                // 第一个 UP 之前的抽数不完整，不计入 UP 平均
                if (result != FiftyFiftyResult.Lost)
                {
                    if (!upUnknown)
                    {
                        upPulls.Add(sinceUp);
                    }

                    upUnknown = false;
                    sinceUp = 0;
                }
            }

            fiveStars.Add(new FiveStarPull(record, sinceFive, result, excluded));
            sinceFive = 0;
        }

        return new GachaPoolStats(
            pool, records.Count, fiveStars.Count, fourStars, sinceFive, sinceFour, guaranteed, fiveStars, won, lost,
            upPulls,
            records.Count == 0 ? null : records[0].Time,
            records.Count == 0 ? null : records[^1].Time,
            skipFirstFiveStar);
    }

    // skipFirstFiveStar：按卡池类型决定是否不计第一个五星，不传时都计入
    public static IReadOnlyList<GachaPoolStats> ComputeAll(
        GachaCatalog catalog,
        IReadOnlyList<GachaRecord> records,
        Func<int, bool>? skipFirstFiveStar = null) =>
        records
            .GroupBy(r => r.PoolType)
            .OrderBy(g => g.Key)
            .Select(g => Compute(catalog.Find(g.Key), g.ToList(), catalog.StandardFiveStars, skipFirstFiveStar?.Invoke(g.Key) ?? false))
            .ToList();
}

// 几个卡池合起来的总数
public sealed record GachaTotals(int Pulls, int FiveStars)
{
    public static GachaTotals Of(IReadOnlyList<GachaPoolStats> pools) =>
        new(pools.Sum(s => s.Total), pools.Sum(s => s.FiveStarCount));
}

public static class GachaPoolOrder
{
    // 按编号排列，新手卡池在最后
    public static IReadOnlyList<GachaPoolStats> Arrange(IReadOnlyList<GachaPoolStats> all) =>
        all.OrderBy(s => s.Pool.Beginner)
            .ThenBy(s => s.Pool.Type)
            .ToList();

    // 能选中的卡池：新手卡池收起时不算；只有新手卡池时始终展开
    public static IReadOnlyList<GachaPoolStats> Selectable(IReadOnlyList<GachaPoolStats> pools, bool beginnerExpanded) =>
        beginnerExpanded || pools.All(s => s.Pool.Beginner)
            ? pools
            : pools.Where(s => !s.Pool.Beginner).ToList();
}
