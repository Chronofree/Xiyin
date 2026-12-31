namespace Xiyin.Core.Todo;

// 设置里按种类关闭提醒，名称会存进设置，不要改
public enum TodoKind
{
    Weekly,

    Tower,

    Activity,

    GachaRecord,
}

public enum TodoSection
{
    // 要做的事
    Task,

    // 即将开始的活动
    Upcoming,

    // 卡池，只看时间
    Banner,
}

// 列表里的一项。Key：同一件事不变，不同来源之间不能相同，不含逗号；EndAt 为 null 时 Key 要包含是哪一期
public sealed record TodoItem(TodoKind Kind, string Key, string Name, DateTimeOffset? EndAt)
{
    public TodoSection Section { get; init; }

    // 即将开始的才有
    public DateTimeOffset? StartAt { get; init; }

    // “2/3”，没有进度时为空
    public string Progress { get; init; } = "";

    public double? Ratio { get; init; }

    // 该处理了：有截止时间的是快到期
    public bool IsSoon { get; init; }

    // 数据够新，可以弹提示
    public bool CanRemind { get; init; }

    public bool CanMarkDone { get; init; }

    // 到时间后重置，不是结束
    public bool Resets { get; init; }

    // 悬停时的补充说明
    public string Detail { get; init; } = "";
}

// 每种待办一个来源，注册后自动生效。已经做完的、数据太旧的不要返回
public interface ITodoSource
{
    IReadOnlyList<TodoItem> GetItems(DateTimeOffset now);
}
