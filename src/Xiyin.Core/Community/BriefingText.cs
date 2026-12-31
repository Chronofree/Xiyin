using System.Globalization;

namespace Xiyin.Core.Community;

public static class BriefingText
{
    // 还没结束的一期标“进行中”
    public static string PeriodLabel(BriefingRecord record) =>
        record.ClosedAt is null ? $"{record.Title} · 进行中" : record.Title;

    // 官方数据统计到昨天
    public static string Caption(BriefingRecord record, DateTimeOffset now, TimeZoneInfo zone)
    {
        var updated = CommunityOverview.UpdatedText(record.FetchedAt, now, zone);
        return record.ClosedAt is null ? $"统计到昨天 · {updated}" : updated;
    }

    // “11%” → “比上期 +11%”，“-5%” → “比上期 -5%”
    public static string Increase(string increase) =>
        increase.Length == 0 ? ""
        : increase.StartsWith('-') ? $"比上期 {increase}"
        : $"比上期 +{increase}";

    // 和官方一样最多保留一位小数，如“57.9%”“-56.3%”
    public static string ChangePercent(long current, long previous)
    {
        var change = Math.Round((current - previous) * 100.0 / previous, 1, MidpointRounding.AwayFromZero);
        return change == 0 ? "0%" : change.ToString("0.#", CultureInfo.InvariantCulture) + "%";
    }

    public static string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    // 图标下载不到时显示的简短名称
    public static string ShortName(int type) => type switch
    {
        1 => "贝币",
        2 => "星声",
        3 => "唤声",
        4 => "浮金·铸潮",
        _ => "",
    };

    // 分布条的长度：占这种资源里最多那一项的百分比
    public static double Percent(long count, long max) =>
        max <= 0 ? 0 : Math.Clamp(count * 100.0 / max, 0, 100);
}
