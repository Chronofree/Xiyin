using Xiyin.Core.Game;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Community;

public sealed record TowerReminderItem(TowerKind Kind, DateTimeOffset EndAt, string Progress);

// 深塔快结束提醒：剩不到 2 天、还没打满时提醒一次
public static class TowerReminder
{
    public static readonly TimeSpan Window = TimeSpan.FromDays(2);

    // 数据太旧时不判断，等刷新后再看
    public static readonly TimeSpan DailyMaxAge = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan RecordMaxAge = TimeSpan.FromDays(1);

    // 逆境深塔、冥歌海墟看每日数据；终焉矩阵看保存的记录里的奖励进度
    public static IReadOnlyList<TowerReminderItem> Due(DailyData? daily, TowerRecord? matrix, DateTimeOffset now)
    {
        var list = new List<TowerReminderItem>();
        if (daily is not null)
        {
            Add(list, TowerKind.Adversity, daily.Tower, now);
            Add(list, TowerKind.Slash, daily.SlashTower, now);
        }

        if (matrix is { Kind: TowerKind.Matrix } saved
            && InWindow(saved.EndAt, now)
            && TowerParser.ReadMatrix(saved.Json) is { TotalReward: > 0 } data
            && data.Reward < data.TotalReward)
        {
            list.Add(new TowerReminderItem(TowerKind.Matrix, saved.EndAt, $"奖励 {data.Reward}/{data.TotalReward}"));
        }

        return list.OrderBy(i => i.Kind).ToList();
    }

    public static string Key(TowerReminderItem item) => $"{TowerKinds.Key(item.Kind)}:{item.EndAt.ToUnixTimeSeconds()}";

    public static Notice Notice(IReadOnlyList<TowerReminderItem> items, string roleName, DateTimeOffset now)
    {
        var parts = items.Select(i => $"{TowerKinds.Name(i.Kind)} {i.Progress}（{CommunityOverview.Remaining(i.EndAt, now)}）");
        return new Notice(NoticeKind.Warning, "深塔快结束了", $"{roleName}：{string.Join("、", parts)}。点击查看。");
    }

    private static void Add(List<TowerReminderItem> list, TowerKind kind, DailyItem? item, DateTimeOffset now)
    {
        if (item is { Total: > 0, ResetAt: { } end } && item.Current < item.Total && InWindow(end, now))
        {
            list.Add(new TowerReminderItem(kind, end, $"{item.Current}/{item.Total}"));
        }
    }

    private static bool InWindow(DateTimeOffset end, DateTimeOffset now) => end > now && end - now <= Window;
}

public interface ITowerReminderService
{
    // 主账号有新的要提醒的就返回提示，并记为已提醒
    Notice? Check();
}

public sealed class TowerReminderService(
    ICommunityAccountStore accounts,
    ICommunityDataService data,
    ITowerRecordStore towers,
    ISettingStore settings,
    TimeProvider time) : ITowerReminderService
{
    // 只保留最近的记录
    private const int KeepKeys = 12;

    public Notice? Check()
    {
        if (MainAccount.Find(accounts.GetAll()) is not { LoginExpired: false } main)
        {
            return null;
        }

        var now = time.GetUtcNow();
        var cached = data.GetCached(main);
        var daily = cached.DailyAt is { } dailyAt && now - dailyAt <= TowerReminder.DailyMaxAge ? cached.Daily : null;

        var periods = towers.GetPeriods(main.UserId, main.RoleId, TowerKind.Matrix);
        var matrix = periods.Count > 0 && now - periods[0].FetchedAt <= TowerReminder.RecordMaxAge
            ? towers.Get(main.UserId, main.RoleId, TowerKind.Matrix, periods[0].EndAt)
            : null;

        var reminded = ReadKeys();
        var fresh = TowerReminder.Due(daily, matrix, now)
            .Where(i => !reminded.Contains(TowerReminder.Key(i)))
            .ToList();
        if (fresh.Count == 0)
        {
            return null;
        }

        var keys = reminded.Concat(fresh.Select(TowerReminder.Key)).ToList();
        settings.Set(SettingKeys.CommunityTowerReminded, string.Join(",", keys.Skip(Math.Max(0, keys.Count - KeepKeys))));
        return TowerReminder.Notice(fresh, main.RoleName, now);
    }

    private List<string> ReadKeys() =>
        (settings.Get(SettingKeys.CommunityTowerReminded) ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .ToList();
}
