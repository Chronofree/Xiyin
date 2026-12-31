using System.Globalization;

namespace Xiyin.Core.Gacha;

public static class GachaText
{
    public const string None = "—";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // 9 位 UID 保留前 3 位和后 3 位
    public static string MaskUid(string uid)
    {
        if (uid.Length <= 4)
        {
            return uid;
        }

        var keep = uid.Length >= 7 ? 3 : 1;
        return Mask(uid, keep, keep);
    }

    // 两个不同的 UID 遮住后一样时，从前面多露几位，直到能分清
    public static (string First, string Second) MaskUidPair(string first, string second)
    {
        var masked = (First: MaskUid(first), Second: MaskUid(second));
        if (first == second || masked.First != masked.Second)
        {
            return masked;
        }

        // 遮住后一样，说明长度相同，不一样的数字在中间
        var end = first.Length >= 7 ? 3 : 1;
        var start = end;
        while (first[start] == second[start])
        {
            start++;
        }

        return (Mask(first, start + 1, end), Mask(second, start + 1, end));
    }

    private static string Mask(string uid, int start, int end) =>
        uid[..start] + new string('*', uid.Length - start - end) + uid[^end..];

    // 记录表里的来源；官方记录不写
    public static string SourceTag(GachaRecordSource source) => source switch
    {
        GachaRecordSource.Manual => "手动",
        GachaRecordSource.Simulated => "模拟",
        _ => "",
    };

    public static string Count(int value) => value.ToString("N0", Invariant);

    public static string Average(double? value) => value is { } v ? v.ToString("0.0", Invariant) : None;

    public static string WinRate(int won, int lost)
    {
        var total = won + lost;
        if (total == 0)
        {
            return None;
        }

        var percent = (int)Math.Round(100.0 * won / total, MidpointRounding.AwayFromZero);
        return $"{percent}%";
    }

    public const string FirstSkipped = "不含第一个五星";

    public static string WinRateDetail(int won, int lost) => $"不歪 {won} 次 · 歪 {lost} 次";

    public static string Date(DateTimeOffset time) => time.ToString("yyyy/MM/dd", Invariant);

    public static string DateRange(DateTimeOffset? first, DateTimeOffset? last)
    {
        if (first is not { } start || last is not { } end)
        {
            return "";
        }

        return start.Date == end.Date ? Date(start) : $"{Date(start)} – {Date(end)}";
    }

    public static string ShortDate(DateTimeOffset time, DateTimeOffset now) =>
        time.Year == now.ToOffset(time.Offset).Year
            ? time.ToString("MM/dd", Invariant)
            : Date(time);

    public static string FiveStarTooltip(FiveStarPull pull) =>
        $"{pull.Record.Time.ToString("yyyy/MM/dd HH:mm:ss", Invariant)} · {pull.Pulls} 抽";

    public static string TierName(LuckTier tier) => tier switch
    {
        LuckTier.Luckiest => "欧皇",
        LuckTier.Lucky => "偏欧",
        LuckTier.Average => "普通",
        LuckTier.Unlucky => "偏非",
        _ => "非酋",
    };

    // 五星记录悬停提示里的欧非说明
    public static string LuckNote(double score)
    {
        var percent = (int)Math.Round(score * 100, MidpointRounding.AwayFromZero);
        var share = percent < 1 ? "不到 1%" : percent > 99 ? "超过 99%" : $"约 {percent}%";
        return $"{TierName(GachaLuck.TierOf(score))} · 比{share} 的情况更早出五星\n按概率估算，不是和其他玩家比较";
    }

    // 五星页的分组说明
    public static string CollectionSummary(IReadOnlyList<CollectedFiveStar> items) =>
        $"{items.Count} 种，共抽到 {Count(items.Sum(i => i.Draws.Count))} 次";

    // 五星页的悬停提示：名称，然后每次一行
    public static string CollectionTooltip(CollectedFiveStar item) =>
        string.Join('\n', item.Draws
            .Select(d => $"{Date(d.Time)} · {d.Pulls} 抽 · {d.PoolName}" + (d.Lost ? " · " + ResultTag(FiftyFiftyResult.Lost) : ""))
            .Prepend(item.Name));

    public static string ResultTag(FiftyFiftyResult result) => result switch
    {
        FiftyFiftyResult.Lost => "歪",
        FiftyFiftyResult.Guaranteed => "保底",
        _ => "",
    };

    public static string PoolHint(GachaPoolStats stats) =>
        stats.NextIsGuaranteed ? "下次必出 UP"
        : stats.FiveStarCount == 0 ? "暂无五星"
        : $"五星 {stats.FiveStarCount} 个";

    // 卡池小卡的读屏名称
    public static string PoolDescription(GachaPoolStats stats) =>
        $"{stats.Pool.Name}，已垫 {stats.SinceFiveStar} 抽，{stats.Pool.FiveStarPity} 抽保底，{PoolHint(stats)}";

    // 五星记录里“已垫”那一行
    public static string ToPity(GachaPoolStats stats) =>
        $"距保底 {Math.Max(0, stats.Pool.FiveStarPity - stats.SinceFiveStar)} 抽";

    public static string Progress(int? completedPools, GachaCatalog catalog)
    {
        if (completedPools is not { } done)
        {
            return "正在查找链接";
        }

        if (done >= GachaSyncService.LastPoolType)
        {
            return "正在保存";
        }

        var next = done + 1;
        return $"正在获取 {next}/{GachaSyncService.LastPoolType} · {catalog.Find(next).Name}";
    }

    public static string RecordTime(DateTimeOffset time) => time.ToString("yyyy/MM/dd HH:mm:ss", Invariant);

    public static string RecordCount(int count) => $"共 {Count(count)} 条";
}