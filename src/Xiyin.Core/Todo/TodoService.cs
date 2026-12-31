using Xiyin.Core.Home;
using Xiyin.Core.Logging;
using Xiyin.Core.Redeem;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Todo;

// Tasks：有截止时间的；Records：没有截止时间的（抽卡记录太久没更新）；Done：手动标记完成的
public sealed record TodoList(
    IReadOnlyList<TodoItem> Tasks,
    IReadOnlyList<TodoItem> Records,
    IReadOnlyList<TodoItem> Upcoming,
    IReadOnlyList<TodoItem> Banners,
    IReadOnlyList<TodoItem> Done)
{
    // 前瞻兑换码，没有时为 null
    public RedeemList? Redeem { get; init; }

    public int UnusedCodes => Redeem?.UnusedCount ?? 0;

    // 快到期的；同时有没用过的兑换码时合起来加 1，只有兑换码时为 0
    public int SoonCount => Tasks.Count(i => i.IsSoon) is > 0 and var count ? count + (UnusedCodes > 0 ? 1 : 0) : 0;

    public int OpenCount => Tasks.Count + Records.Count;

    public bool IsEmpty => Redeem is null && OpenCount + Upcoming.Count + Banners.Count + Done.Count == 0;
}

public interface ITodoService
{
    TodoList GetList();

    // 有新的要提醒的就合成一条提示，并记为已提醒
    HomeNotice? Check();

    void SetDone(TodoItem item, bool done);
}

public sealed class TodoService(
    IEnumerable<ITodoSource> sources,
    IRedeemService redeem,
    ITodoSettings todoSettings,
    ISettingStore settings,
    TimeProvider time) : ITodoService
{
    private readonly Lock _lock = new();
    private readonly TodoMarks _reminded = new(settings, SettingKeys.TodoReminded);
    private readonly TodoMarks _done = new(settings, SettingKeys.TodoDone);

    public TodoList GetList()
    {
        var items = Collect(time.GetUtcNow());
        var tasks = items.Where(i => i.Section == TodoSection.Task).ToList();
        var open = _done.Unmarked(tasks);
        return new TodoList(
            open.Where(i => i.EndAt is not null).OrderBy(i => i.EndAt).ToList(),
            open.Where(i => i.EndAt is null).ToList(),
            items.Where(i => i.Section == TodoSection.Upcoming).OrderBy(i => i.StartAt).ToList(),
            items.Where(i => i.Section == TodoSection.Banner).OrderBy(i => i.EndAt).ToList(),
            tasks.Except(open).OrderBy(i => i.EndAt).ToList())
        {
            Redeem = GetRedeem(),
        };
    }

    public HomeNotice? Check()
    {
        // 同时检查两次时只提醒一次
        lock (_lock)
        {
            var now = time.GetUtcNow();
            var soon = _done.Unmarked(Collect(now).Where(i => i is { Section: TodoSection.Task, IsSoon: true }));
            var fresh = _reminded.Unmarked(soon.Where(i => i.CanRemind));
            if (fresh.Count == 0)
            {
                return null;
            }

            _reminded.Set(fresh, marked: true, now);
            return TodoText.Notice(soon, fresh, GetRedeem() is { UnusedCount: > 0 });
        }
    }

    public void SetDone(TodoItem item, bool done)
    {
        lock (_lock)
        {
            _done.Set([item], done, time.GetUtcNow());
        }
    }

    // 出错时不影响其他待办
    private RedeemList? GetRedeem()
    {
        try
        {
            return redeem.Get();
        }
        catch (Exception e)
        {
            Log.Warning("待办", "兑换码读取失败", e);
            return null;
        }
    }

    private List<TodoItem> Collect(DateTimeOffset now)
    {
        var items = new List<TodoItem>();
        foreach (var source in sources)
        {
            // 一个来源出错不影响其他的
            try
            {
                items.AddRange(source.GetItems(now));
            }
            catch (Exception e)
            {
                Log.Warning("待办", $"{source.GetType().Name} 读取失败", e);
            }
        }

        return items
            .Where(i => i.EndAt is not { } end || end > now)
            .Select(i => i.IsSoon && !todoSettings.GetRemind(i.Kind) ? i with { IsSoon = false } : i)
            .ToList();
    }
}
