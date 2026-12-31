using Xiyin.Core.Todo;

namespace Xiyin.Core.Community;

// 主账号的周常：剩不到 2 天、还没做完的
public sealed class WeeklyTodoSource(ICommunityAccountStore accounts, ICommunityDataService data) : ITodoSource
{
    private static readonly TimeSpan Window = TimeSpan.FromDays(2);
    private static readonly TimeSpan ServerOffset = TimeSpan.FromHours(8);

    public IReadOnlyList<TodoItem> GetItems(DateTimeOffset now)
    {
        if (MainAccount.Find(accounts.GetAll()) is not { LoginExpired: false } main)
        {
            return [];
        }

        var snapshot = data.GetCached(main);
        return DailySnapshotAge.Read(snapshot, now) is { } daily
            ? Due(daily.Data, snapshot.DailyAt ?? now, daily.CanRemind, now)
            : [];
    }

    public static IReadOnlyList<TodoItem> Due(DailyData daily, DateTimeOffset fetchedAt, bool canRemind, DateTimeOffset now)
    {
        var list = new List<TodoItem>();
        Add("weekly", daily.Weekly, "战歌重奏");
        Add("weekly-rouge", daily.WeeklyRouge, "千道门扉的异想");
        Add("weekly-frame", daily.WeeklyFrame, "周度游历");
        return list;

        void Add(string key, DailyItem? item, string fallback)
        {
            if (item is not { Total: > 0 } || item.Current >= item.Total)
            {
                return;
            }

            // 官方没给重置时间，按读取数据那一周算；已经过了就是上周的数据
            var end = item.ResetAt ?? NextReset(fetchedAt);
            if (end <= now || end - now > Window)
            {
                return;
            }

            list.Add(new TodoItem(TodoKind.Weekly, key, item.Name.Length > 0 ? item.Name : fallback, end)
            {
                Progress = $"{item.Current}/{item.Total}",
                Ratio = (double)item.Current / item.Total,
                IsSoon = true,
                CanRemind = canRemind,
                Resets = true,
            });
        }
    }

    // 每周一 04:00（UTC+8）
    public static DateTimeOffset NextReset(DateTimeOffset at)
    {
        var local = at.ToOffset(ServerOffset);
        var days = ((int)DayOfWeek.Monday - (int)local.DayOfWeek + 7) % 7;
        var reset = new DateTimeOffset(local.Date.AddDays(days).AddHours(4), ServerOffset);
        return reset > at ? reset : reset.AddDays(7);
    }
}
