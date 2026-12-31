namespace Xiyin.Core.Gacha;

// 抽到一次；Pulls：花了多少抽
public sealed record FiveStarDraw(DateTimeOffset Time, int Pulls, string PoolName, bool Lost);

// 一个五星抽到过的全部记录，新的在前
public sealed record CollectedFiveStar(string Name, string ItemType, IReadOnlyList<FiveStarDraw> Draws)
{
    public bool IsWeapon => ItemType == GachaIconIndex.WeaponType;
}

// 把所有卡池的五星合在一起。只统计五星：手动补全的记录一般没有四星，统计出来会错
public static class GachaCollection
{
    // 按物品编号合并，手动补的没有编号，按名称并到官方记录里；次数多的在前，次数相同时最近抽到的在前
    public static IReadOnlyList<CollectedFiveStar> Summarize(IReadOnlyList<GachaPoolStats> pools)
    {
        var pulls = pools.SelectMany(s => s.FiveStars.Select(f => (s.Pool, Pull: f))).ToList();
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (_, pull) in pulls)
        {
            if (!GachaItems.IsNameOnly(pull.Record.ItemId))
            {
                ids.TryAdd(pull.Record.Name, pull.Record.ItemId);
            }
        }

        return pulls
            .GroupBy(x => GachaItems.IsNameOnly(x.Pull.Record.ItemId)
                ? ids.GetValueOrDefault(x.Pull.Record.Name, x.Pull.Record.ItemId)
                : x.Pull.Record.ItemId)
            .Select(g =>
            {
                var draws = g.OrderByDescending(x => x.Pull.Record.Time).ToList();
                var latest = draws[0].Pull.Record;
                return new CollectedFiveStar(
                    latest.Name,
                    latest.ItemType,
                    draws.Select(x => new FiveStarDraw(
                        x.Pull.Record.Time,
                        x.Pull.Pulls,
                        x.Pool.DisplayName,
                        x.Pull.Result == FiftyFiftyResult.Lost)).ToList());
            })
            .OrderByDescending(c => c.Draws.Count)
            .ThenByDescending(c => c.Draws[0].Time)
            .ToList();
    }
}
