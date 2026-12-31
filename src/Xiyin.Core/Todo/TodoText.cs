using System.Globalization;
using Xiyin.Core.Community;
using Xiyin.Core.Game;
using Xiyin.Core.Home;
using Xiyin.Core.Redeem;

namespace Xiyin.Core.Todo;

public static class TodoText
{
    private const int NamesInNotice = 2;
    private const string Weekdays = "日一二三四五六";
    private const string RedeemName = "前瞻兑换码";

    // 主页入口：“3 项快到期”“3 个兑换码”，都没有时是没做完的总数
    public static string Entry(TodoList list) =>
        list.SoonCount > 0 ? $"{list.SoonCount} 项快到期"
        : list.UnusedCodes > 0 ? $"{list.UnusedCodes} 个兑换码"
        : $"{list.OpenCount}";

    // soon：全部该处理的，数量和主页入口一致；fresh：其中这次新提醒的，写在前面；hasCodes：有没用过的兑换码，算 1 项
    public static HomeNotice Notice(IReadOnlyList<TodoItem> soon, IReadOnlyList<TodoItem> fresh, bool hasCodes = false)
    {
        var record = fresh.FirstOrDefault(i => i.EndAt is null);
        if (record is not null && fresh.All(i => i.EndAt is null))
        {
            return new HomeNotice(new Notice(NoticeKind.Warning, record.Name, record.Detail), HomeNoticeTarget.Gacha);
        }

        var names = soon
            .Where(i => i.EndAt is not null)
            .OrderBy(i => !fresh.Contains(i))
            .ThenBy(i => i.EndAt)
            .Select(NameWithProgress)
            .ToList();
        if (hasCodes)
        {
            names.Add(RedeemName);
        }

        var text = string.Join('、', names.Take(NamesInNotice));
        if (names.Count > NamesInNotice)
        {
            text += $" 等 {names.Count} 项";
        }

        if (record is not null)
        {
            text += $"\n{record.Name}";
        }

        return new HomeNotice(new Notice(NoticeKind.Warning, $"{names.Count} 项快到期", text), HomeNoticeTarget.TodoList);
    }

    // 右边的时间：“剩余 2 天”“2 天后开始”
    public static string Time(TodoItem item, DateTimeOffset now)
    {
        if (item.Section != TodoSection.Upcoming || item.StartAt is not { } start)
        {
            return CommunityOverview.Remaining(item.EndAt, now);
        }

        var left = start - now;
        return left >= TimeSpan.FromDays(2) ? $"{(int)left.TotalDays} 天后开始"
            : left >= TimeSpan.FromHours(1) ? $"{(int)left.TotalHours} 小时后开始"
            : "即将开始";
    }

    // 悬停提示：“1月4日 周一 04:00 重置”
    public static string Tip(TodoItem item, TimeZoneInfo zone)
    {
        var (at, action) = item.Section == TodoSection.Upcoming
            ? (item.StartAt, "开始")
            : (item.EndAt, item.Resets ? "重置" : "结束");
        if (at is not { } time)
        {
            return item.Detail;
        }

        var text = $"{Clock(time, zone)} {action}";
        return item.Detail.Length > 0 ? $"{text}\n{item.Detail}" : text;
    }

    // 兑换码的有效期；推算的写“约”
    public static string RedeemTime(RedeemList list, DateTimeOffset now)
    {
        var text = CommunityOverview.Remaining(list.ExpiresAt, now);
        return list.IsEstimated ? text.Replace("剩余 ", "剩余约 ") : text;
    }

    public static string RedeemTip(RedeemList list, TimeZoneInfo zone) =>
        $"{Clock(list.ExpiresAt, zone)} {(list.IsEstimated ? "前后截止" : "截止")}";

    private static string Clock(DateTimeOffset time, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(time, zone);
        var clock = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        return $"{local.Month}月{local.Day}日 周{Weekdays[(int)local.DayOfWeek]} {clock}";
    }

    private static string NameWithProgress(TodoItem item) =>
        item.Progress.Length > 0 ? $"{item.Name} {item.Progress}" : item.Name;
}
