using Xiyin.Core.Todo;

namespace Xiyin.Features.Launcher;

// 待办列表里的一行
public sealed record TodoRow(TodoItem Item, string Time, string Tip, bool IsDone)
{
    // 超过这么多字可能显示不全，悬停提示里写全名
    private const int LongName = 12;

    public string Name => Item.Name;

    public string Progress => Item.Progress;

    // 周常和深塔看进度环，活动手动打勾
    public bool ShowRing => Item.Ratio is not null;

    public double Ratio => Item.Ratio ?? 0;

    public bool ShowCheck => Item.CanMarkDone;

    public bool HasMark => ShowRing || ShowCheck;

    // 能跳到别的页面
    public bool IsClickable => Item.Kind is TodoKind.Weekly or TodoKind.Tower or TodoKind.GachaRecord;

    public bool IsSoon => Item.IsSoon && !IsDone;

    public bool IsNotSoon => !IsSoon;

    public string CheckName => IsDone ? $"取消完成：{Name}" : $"标记为已完成：{Name}";

    public string FullText => $"{Name} {Progress} {Time}";

    public static TodoRow From(TodoItem item, DateTimeOffset now, TimeZoneInfo zone, bool isDone = false)
    {
        var tip = TodoText.Tip(item, zone);
        return new TodoRow(item, TodoText.Time(item, now), item.Name.Length > LongName ? $"{item.Name}\n{tip}" : tip, isDone);
    }
}
