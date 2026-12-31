namespace Xiyin.Core.Gacha;

// 合并官方记录时，对补全的记录要做的调整。官方记录不会被修改或删除
public sealed record GachaAdjustment(IReadOnlyList<GachaRecord> Removed, IReadOnlyList<GachaRecord> Added)
{
    // 官方记录里没有、已经去掉的五星，可能是补全时日期写错了
    public IReadOnlyList<string> Dropped { get; init; } = [];

    // 日期相近、可能重复的五星，保留着请用户核对
    public IReadOnlyList<string> Suspects { get; init; } = [];

    // 由官方记录代替的条数
    public int Replaced => Removed.Count - Added.Count;
}

// 官方记录和补全的记录合并：有官方记录的部分以官方为准，补全的只留在它前面，五星的抽数不变
public sealed class GachaReconciler(GachaCatalog catalog, Random? random = null)
{
    public static readonly TimeSpan SuspectRange = TimeSpan.FromDays(30);

    private readonly Random _random = random ?? Random.Shared;
    private readonly List<GachaRecord> _removed = [];
    private readonly List<GachaRecord> _added = [];
    private readonly List<string> _dropped = [];
    private readonly List<string> _suspects = [];

    // 到目前为止的全部调整
    public GachaAdjustment Adjustment => new(_removed, _added) { Dropped = _dropped, Suspects = _suspects };

    // 可以多次调用，结果累加。两组记录都是同一个账号的。existing 里可以有补全的；official 是官方记录。
    // complete：official 从最早一条起没有遗漏（刚从接口获取的）
    public GachaAdjustment Reconcile(IReadOnlyList<GachaRecord> existing, IReadOnlyList<GachaRecord> official, bool complete)
    {
        var items = new GachaItems(existing.Concat(official));
        foreach (var incoming in official.GroupBy(r => r.PoolType))
        {
            var pool = existing.Where(r => r.PoolType == incoming.Key).ToList();
            if (pool.Any(r => r.Source != GachaRecordSource.Official))
            {
                pool.Sort(GachaTimeline.Compare);
                ReconcilePool(catalog.Find(incoming.Key), pool, incoming.ToList(), complete, items);
            }
        }

        return Adjustment;
    }

    private void ReconcilePool(
        GachaPool pool, List<GachaRecord> existing, List<GachaRecord> official, bool complete, GachaItems items)
    {
        var known = existing.Where(r => r.Source == GachaRecordSource.Official).Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        var fresh = official.Where(r => !known.Contains(r.Id)).ToList();
        DateTimeOffset? completeFrom = complete ? official.Min(r => r.Time) : null;

        var twins = FindTwins(existing, fresh);
        var removed = new HashSet<string>(StringComparer.Ordinal);
        var targets = new List<(string Id, int Pulls)>();

        // 按五星分段
        var start = 0;
        DateTimeOffset? previousFive = null;
        while (start < existing.Count)
        {
            var five = existing.FindIndex(start, r => r.Rank == 5);
            var end = five < 0 ? existing.Count - 1 : five;
            var segment = existing.GetRange(start, end - start + 1);
            var last = segment[^1];

            var covered = segment.Where(r => r.Source != GachaRecordSource.Official && r.Time >= completeFrom).ToList();
            if (five >= 0 && last.Source != GachaRecordSource.Official
                && (twins.ContainsKey(last.Id) || last.Time >= completeFrom))
            {
                // 补的五星已经有官方记录，连同它前面自动补齐的一起换掉
                covered.AddRange(segment.Where(r => r.Source == GachaRecordSource.Simulated));
                covered.Add(last);
                if (twins.TryGetValue(last.Id, out var twin))
                {
                    targets.Add((twin, segment.Count));
                }
                else
                {
                    _dropped.Add(last.Name);
                }
            }
            else if (five >= 0)
            {
                // 这一段里多了官方记录，自动补齐的要相应减少
                if (fresh.Any(r => (previousFive is null || r.Time > previousFive) && r.Time <= last.Time))
                {
                    covered.AddRange(segment.Where(r => r.Source == GachaRecordSource.Simulated));
                }

                if (covered.Count > 0)
                {
                    targets.Add((last.Id, segment.Count));
                }
            }

            removed.UnionWith(covered.Select(r => r.Id));
            previousFive = five >= 0 ? last.Time : previousFive;
            start = end + 1;
        }

        _removed.AddRange(existing.Where(r => removed.Contains(r.Id)));
        var kept = existing.Where(r => !removed.Contains(r.Id)).ToList();
        AddSuspects(kept, fresh);

        kept.AddRange(fresh);
        kept.Sort(GachaTimeline.Compare);
        Refill(new GachaTimeline(kept[0].PlayerId, pool.Type, kept), pool, targets, fresh, completeFrom, items);
    }

    // 同一天、同名的五星是同一次抽卡：补的记录 ID → 官方记录 ID。从新到旧配对
    private static Dictionary<string, string> FindTwins(List<GachaRecord> existing, List<GachaRecord> fresh)
    {
        var twins = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var official in fresh.Where(r => r.Rank == 5).OrderByDescending(r => r.Time))
        {
            var twin = existing.FindLast(r =>
                r.Rank == 5
                && r.Source != GachaRecordSource.Official
                && r.Name == official.Name
                && r.Time.Date == official.Time.Date
                && !twins.ContainsKey(r.Id));
            if (twin is not null)
            {
                twins.Add(twin.Id, official.Id);
            }
        }

        return twins;
    }

    private void AddSuspects(List<GachaRecord> kept, List<GachaRecord> fresh)
    {
        foreach (var record in kept.Where(r => r.Rank == 5 && r.Source != GachaRecordSource.Official))
        {
            if (!_suspects.Contains(record.Name)
                && fresh.Any(f => f.Rank == 5 && f.Name == record.Name && (f.Time - record.Time).Duration() <= SuspectRange))
            {
                _suspects.Add(record.Name);
            }
        }
    }

    // 换掉以后五星的抽数变少了，在官方记录前面补回来
    private void Refill(
        GachaTimeline timeline, GachaPool pool, List<(string Id, int Pulls)> targets,
        List<GachaRecord> fresh, DateTimeOffset? completeFrom, GachaItems items)
    {
        if (items.ThreeStars.Count == 0 || items.FourStars.Count == 0)
        {
            return;
        }

        var entries = timeline.Entries;
        foreach (var (id, pulls) in targets)
        {
            var end = entries.FindIndex(e => e.Record.Id == id);
            var start = end;
            while (start > 0 && entries[start - 1].Record.Rank != 5)
            {
                start--;
            }

            // 上一个五星也是这次的官方记录，中间的条数就是准的
            if (start > 0 && (entries[start - 1].Record.Time >= completeFrom || fresh.Contains(entries[start - 1].Record)))
            {
                continue;
            }

            var missing = Math.Min(pulls, pool.FiveStarPity) - (end - start + 1);
            if (missing > 0 && timeline.Fill(start, end, missing, items, _random) is { } filled)
            {
                _added.AddRange(filled);
            }
        }
    }
}
