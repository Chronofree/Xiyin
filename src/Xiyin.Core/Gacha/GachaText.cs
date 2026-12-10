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
        return uid[..keep] + new string('*', uid.Length - keep * 2) + uid[^keep..];
    }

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

    public static string ResultTag(FiftyFiftyResult result) => result switch
    {
        FiftyFiftyResult.Lost => "歪",
        FiftyFiftyResult.Guaranteed => "保底",
        _ => "",
    };

    public static string PoolHint(GachaPoolStats stats) =>
        stats.NextIsGuaranteed ? "下次必出 UP"
        : stats.FiveStarCount == 0 ? "还没有五星"
        : $"五星 {stats.FiveStarCount} 个";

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