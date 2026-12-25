using Xiyin.Core.Game;

namespace Xiyin.Core.Community;

public readonly record struct SignMonth(int Year, int Month) : IComparable<SignMonth>
{
    // 按服务器时间（东八区）算月份
    public static SignMonth Of(DateTimeOffset time)
    {
        var local = time.ToOffset(SignSchedule.ServerOffset);
        return new SignMonth(local.Year, local.Month);
    }

    public SignMonth AddMonths(int months)
    {
        var date = new DateOnly(Year, Month, 1).AddMonths(months);
        return new SignMonth(date.Year, date.Month);
    }

    public bool Contains(DateTimeOffset time) => Of(time) == this;

    public int CompareTo(SignMonth other) => (Year * 12 + Month).CompareTo(other.Year * 12 + other.Month);

    public string Label => $"{Year}年{Month}月";
}

public sealed record SignCalendarCell(int Day, string Name, int Count, string IconUrl, bool Signed, bool IsToday);

public sealed record SignItemTotal(string Name, int Count, string IconUrl);

public static class SignStats
{
    // 已签的天数从第 1 格开始打勾；今天要签（或刚签）的那一格描边
    public static IReadOnlyList<SignCalendarCell> Calendar(SignStatus status)
    {
        var today = status.SignedToday ? status.SignedDays : status.SignedDays + 1;
        return status.Rewards
            .OrderBy(r => r.Day)
            .Select(r => new SignCalendarCell(r.Day, r.Name, r.Count, r.IconUrl, r.Day <= status.SignedDays, r.Day == today))
            .ToList();
    }

    public static string Summary(SignStatus status) => $"本月已签 {status.SignedDays} 天 · 漏签 {status.MissedDays} 天";

    // 同一物品合计，数量多的在前
    public static IReadOnlyList<SignItemTotal> Sum(IEnumerable<SignRecord> records) =>
        records
            .GroupBy(r => (r.GoodsId, r.Name))
            .Select(g => new SignItemTotal(g.Key.Name, g.Sum(r => r.Count), g.Select(r => r.IconUrl).FirstOrDefault(u => u.Length > 0) ?? ""))
            .OrderByDescending(t => t.Count)
            .ThenBy(t => t.Name, StringComparer.Ordinal)
            .ToList();

    public static IReadOnlyList<SignItemTotal> SumMonth(IEnumerable<SignRecord> records, SignMonth month) =>
        Sum(records.Where(r => month.Contains(r.Time)));

    public static SignMonth? FirstMonth(IReadOnlyCollection<SignRecord> records) =>
        records.Count == 0 ? null : SignMonth.Of(records.Min(r => r.Time));

    public static string TotalCaption(IReadOnlyCollection<SignRecord> records) =>
        FirstMonth(records) is { } first ? $"{first.Label}起 · {records.Count} 条记录" : "暂无记录";
}

public static class SignMessages
{
    // 主页的小提示：有没看过的失败报告时提示一次
    public static Notice? HomeNotice(SignReport? report)
    {
        if (report is not { Seen: false, Failures.Count: > 0 })
        {
            return null;
        }

        var text = report.Failures.Count == 1
            ? $"{report.Failures[0].RoleName}：{Reason(report.Failures[0])}。"
            : $"{report.Failures.Count} 个角色签到失败：{string.Join("、", report.Failures.Select(f => f.RoleName))}。";
        return new Notice(NoticeKind.Error, "自动签到失败", text + "点击查看。");
    }

    // 账号信息页的提示条：只看今天（服务器时间）的报告
    public static string? BannerText(SignReport? report, DateTimeOffset now)
    {
        if (report is not { Failures.Count: > 0 } || SignSchedule.ServerDay(report.Time) != SignSchedule.ServerDay(now))
        {
            return null;
        }

        var lines = string.Join("；", report.Failures.Select(f => $"{f.RoleName}：{Reason(f)}"));
        var next = report.Failures.Any(f => f.LoginExpired)
            ? "登录已失效的角色需要重新登录，其他角色可在“签到”中点击“立即签到”重试。"
            : "可在“签到”中点击“立即签到”重试，或等待明天自动签到。";
        return $"{lines}。{next}";
    }

    private static string Reason(SignFailure failure) => failure.LoginExpired ? "登录已失效" : failure.Message;
}
