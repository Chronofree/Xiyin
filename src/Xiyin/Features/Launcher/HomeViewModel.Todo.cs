using CommunityToolkit.Mvvm.ComponentModel;
using Xiyin.Core.Logging;
using Xiyin.Core.Todo;

namespace Xiyin.Features.Launcher;

// 主页的待办：信息卡里的入口和弹出的列表
public sealed partial class HomeViewModel
{
    private int _todoVersion;

    // ===== 入口 =====

    [ObservableProperty]
    public partial bool ShowTodoEntry { get; set; }

    // “4”“3 项快到期”“3 个兑换码”
    [ObservableProperty]
    public partial string TodoEntryText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TodoStateName))]
    public partial bool IsTodoSoon { get; set; }

    public string TodoStateName => IsTodoSoon ? "TodoSoon" : "TodoNormal";

    // ===== 列表 =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTodoAllDone))]
    public partial IReadOnlyList<TodoRow> TodoTasks { get; set; } = [];

    // 抽卡记录太久没更新，固定在底部
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTodoRecords))]
    public partial IReadOnlyList<TodoRow> TodoRecords { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTodoUpcoming))]
    public partial IReadOnlyList<TodoRow> TodoUpcoming { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTodoBanners))]
    public partial IReadOnlyList<TodoRow> TodoBanners { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTodoDone), nameof(TodoDoneText), nameof(IsTodoAllDone))]
    public partial IReadOnlyList<TodoRow> TodoDone { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TodoDoneGlyph))]
    public partial bool IsTodoDoneExpanded { get; set; }

    public bool HasTodoRecords => TodoRecords.Count > 0;

    public bool HasTodoUpcoming => TodoUpcoming.Count > 0;

    public bool HasTodoBanners => TodoBanners.Count > 0;

    public bool HasTodoDone => TodoDone.Count > 0;

    public bool IsTodoAllDone => TodoTasks.Count == 0 && TodoDone.Count > 0;

    public string TodoDoneText => $"已完成 {TodoDone.Count}";

    public string TodoDoneGlyph => IsTodoDoneExpanded ? "\uE70D" : "\uE76C";

    // 只保存，由列表播完动画后再刷新；没存上返回 false
    public async Task<bool> SetTodoDoneAsync(TodoRow row, bool done)
    {
        try
        {
            await Task.Run(() => todos.SetDone(row.Item, done));
        }
        catch (Exception e)
        {
            Log.Warning("待办", "保存完成标记失败", e);
            return false;
        }

        return true;
    }

    public async Task RefreshTodosAsync()
    {
        var version = ++_todoVersion;
        TodoList list;
        try
        {
            list = await Task.Run(todos.GetList);
        }
        catch (Exception e)
        {
            Log.Warning("待办", "读取失败", e);
            return;
        }

        if (_dispatcher is not null && version == _todoVersion)
        {
            ApplyTodos(list);
        }
    }

    private void ApplyTodos(TodoList list)
    {
        ApplyRedeem(list.Redeem);
        TodoTasks = Rows(TodoTasks, list.Tasks);
        TodoRecords = Rows(TodoRecords, list.Records);
        TodoUpcoming = Rows(TodoUpcoming, list.Upcoming);
        TodoBanners = Rows(TodoBanners, list.Banners);
        TodoDone = Rows(TodoDone, list.Done, isDone: true);

        IsTodoSoon = list.SoonCount > 0 || list.UnusedCodes > 0;
        TodoEntryText = TodoText.Entry(list);
        ShowTodoEntry = !list.IsEmpty;
    }

    // 每分钟刷新一次，没有变化时保留原来的，列表开着时不会闪
    private IReadOnlyList<TodoRow> Rows(IReadOnlyList<TodoRow> current, IReadOnlyList<TodoItem> items, bool isDone = false)
    {
        var now = time.GetUtcNow();
        var rows = items.Select(i => TodoRow.From(i, now, time.LocalTimeZone, isDone)).ToList();
        return current.SequenceEqual(rows) ? current : rows;
    }
}
