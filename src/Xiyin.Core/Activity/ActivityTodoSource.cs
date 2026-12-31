using Xiyin.Core.Community;
using Xiyin.Core.Todo;

namespace Xiyin.Core.Activity;

// 版本活动和卡池：进行中的活动都列出，剩不到 3 天时提醒；7 天内开始的放在“即将开始”
public sealed class ActivityTodoSource(IActivityService activities) : ITodoSource
{
    private static readonly TimeSpan SoonWindow = TimeSpan.FromDays(3);
    private static readonly TimeSpan UpcomingWindow = TimeSpan.FromDays(7);

    public IReadOnlyList<TodoItem> GetItems(DateTimeOffset now)
    {
        if (activities.Get() is not { } data)
        {
            return [];
        }

        // 深塔有自己的来源，能看进度
        var towers = TowerKinds.All.Select(TowerKinds.Name).ToHashSet();
        var events = data.Events.Where(e => e.EndAt > now && !towers.Contains(e.Name)).ToList();

        var running = events.Where(e => e.StartAt <= now).Select(e => new TodoItem(TodoKind.Activity, Key(e), e.Name, e.EndAt)
        {
            IsSoon = e.EndAt - now <= SoonWindow,
            CanRemind = true,
            CanMarkDone = true,
        });

        var upcoming = events
            .Where(e => e.StartAt > now && e.StartAt - now <= UpcomingWindow)
            .Select(e => new TodoItem(TodoKind.Activity, Key(e), e.Name, e.EndAt)
            {
                Section = TodoSection.Upcoming,
                StartAt = e.StartAt,
            });

        // 截止时间相同的合成一行，写种类；池子的名称放在悬停提示里
        var banners = data.Banners
            .Where(b => b.StartAt <= now && b.EndAt > now)
            .GroupBy(b => b.EndAt)
            .Select(g => new TodoItem(
                TodoKind.Activity, "banner", string.Join('、', g.Select(b => b.Group.Length > 0 ? b.Group : b.Name).Distinct()), g.Key)
            {
                Section = TodoSection.Banner,
                Detail = string.Join('、', g.Select(b => b.Name).Distinct()),
            });

        return [.. running, .. upcoming, .. banners];
    }

    private static string Key(ActivityPeriod period) => $"event-{period.Name.Replace(',', '_')}";
}
