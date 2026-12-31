using Xiyin.Core.Todo;

namespace Xiyin.Core.Community;

// 主账号的深塔：剩不到 2 天、还没打满的
public sealed class TowerTodoSource(
    ICommunityAccountStore accounts,
    ICommunityDataService data,
    ITowerRecordStore towers) : ITodoSource
{
    private static readonly TimeSpan Window = TimeSpan.FromDays(2);

    public IReadOnlyList<TodoItem> GetItems(DateTimeOffset now)
    {
        if (MainAccount.Find(accounts.GetAll()) is not { LoginExpired: false } main)
        {
            return [];
        }

        var periods = towers.GetPeriods(main.UserId, main.RoleId, TowerKind.Matrix);
        var matrix = periods.Count > 0 && now - periods[0].FetchedAt <= DailySnapshotAge.List
            ? towers.Get(main.UserId, main.RoleId, TowerKind.Matrix, periods[0].EndAt)
            : null;

        return Due(DailySnapshotAge.Read(data.GetCached(main), now), matrix, now);
    }

    // 逆境深塔、冥歌海墟看每日数据；终焉矩阵看保存的记录里的奖励进度
    public static IReadOnlyList<TodoItem> Due((DailyData Data, bool CanRemind)? daily, TowerRecord? matrix, DateTimeOffset now)
    {
        var list = new List<TodoItem>();
        AddDaily(TowerKind.Adversity, daily?.Data.Tower);

        if (matrix is { Kind: TowerKind.Matrix } saved
            && InWindow(saved.EndAt, now)
            && TowerParser.ReadMatrix(saved.Json) is { TotalReward: > 0 } reward
            && reward.Reward < reward.TotalReward)
        {
            Add(TowerKind.Matrix, saved.EndAt, "奖励 ", reward.Reward, reward.TotalReward, canRemind: true);
        }

        AddDaily(TowerKind.Slash, daily?.Data.SlashTower);
        return list;

        void AddDaily(TowerKind kind, DailyItem? item)
        {
            if (item is { Total: > 0, ResetAt: { } end } && item.Current < item.Total && InWindow(end, now))
            {
                Add(kind, end, "", item.Current, item.Total, daily?.CanRemind == true);
            }
        }

        void Add(TowerKind kind, DateTimeOffset end, string label, int current, int total, bool canRemind) =>
            list.Add(new TodoItem(TodoKind.Tower, TowerKinds.Key(kind), TowerKinds.Name(kind), end)
            {
                Progress = $"{label}{current}/{total}",
                Ratio = (double)current / total,
                IsSoon = true,
                CanRemind = canRemind,
            });
    }

    private static bool InWindow(DateTimeOffset end, DateTimeOffset now) => end > now && end - now <= Window;
}
