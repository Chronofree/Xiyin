using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Xiyin.Core.PlayTime;

namespace Xiyin.Features.PlayTime;

public sealed partial class PlayTimeViewModel(IPlayTimeService playTime) : ObservableObject
{
    private DispatcherQueue? _dispatcher;
    private PlayTimeSnapshot? _snapshot;
    private DateOnly? _anchor;
    private DateOnly? _selectedDay;

    // ===== 数字卡 =====

    [ObservableProperty]
    public partial string TodayText { get; set; } = PlayTimeText.NoRecord;

    [ObservableProperty]
    public partial string WeekText { get; set; } = PlayTimeText.NoRecord;

    [ObservableProperty]
    public partial string TotalText { get; set; } = PlayTimeText.NoRecord;

    [ObservableProperty]
    public partial string ComparisonText { get; set; } = "";

    [ObservableProperty]
    public partial bool HasRecords { get; set; }

    // ===== 周 / 月与翻页 =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentPeriodText), nameof(IsMonth))]
    public partial ChartPeriod Period { get; set; } = ChartPeriod.Week;

    public string CurrentPeriodText => Period == ChartPeriod.Week ? "本周" : "本月";

    public bool IsMonth => Period == ChartPeriod.Month;

    [ObservableProperty]
    public partial string RangeText { get; set; } = "";

    [ObservableProperty]
    public partial string AverageText { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial bool CanGoNext { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GoToCurrentCommand))]
    public partial bool CanGoToCurrent { get; set; }

    // ===== 图表数据 =====

    [ObservableProperty]
    public partial ChartData? Chart { get; set; }

    // 只有月视图有：柱状图上标出时间轴是哪一周
    [ObservableProperty]
    public partial ChartSelection? Selection { get; set; }

    [ObservableProperty]
    public partial HeatmapData? Heatmap { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<TimelineRow> Timeline { get; set; } = [];

    [ObservableProperty]
    public partial string TimelineRangeText { get; set; } = "";

    public TimeZoneInfo Zone => _snapshot?.Zone ?? TimeZoneInfo.Local;

    // ===== 页面进入与离开 =====

    public void Activate()
    {
        if (_dispatcher is not null)
        {
            return;
        }

        _dispatcher = DispatcherQueue.GetForCurrentThread();
        playTime.Changed += OnPlayTimeChanged;
        Refresh();
    }

    public void Deactivate()
    {
        playTime.Changed -= OnPlayTimeChanged;
        _dispatcher = null;
    }

    // 游戏开始、结束和运行中每分钟各触发一次
    private void OnPlayTimeChanged(object? sender, EventArgs e) => _dispatcher?.TryEnqueue(Refresh);

    public void SetPeriod(ChartPeriod period)
    {
        if (Period == period)
        {
            return;
        }

        Period = period;
        _selectedDay = null;
        Rebuild();
    }

    [RelayCommand]
    private void Previous() => Move(-1);

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private void Next() => Move(1);

    [RelayCommand(CanExecute = nameof(CanGoToCurrent))]
    private void GoToCurrent()
    {
        _anchor = _snapshot?.Today;
        _selectedDay = null;
        Rebuild();
    }

    // 月视图点了某一天：时间轴跳到那一周，柱状图不变
    public void SelectDay(DateOnly day)
    {
        if (_snapshot is not { } snapshot || Selection?.CanOpen(day) != true)
        {
            return;
        }

        _anchor = day;
        _selectedDay = day;
        RebuildWeek(snapshot, day);
    }

    // 重新读取记录
    private void Refresh()
    {
        var snapshot = playTime.GetSnapshot();
        _snapshot = snapshot;
        _anchor ??= snapshot.Today;

        var summary = snapshot.Summarize();
        HasRecords = summary.HasRecords;
        TodayText = PlayTimeText.Duration(summary, summary.Today);
        WeekText = PlayTimeText.Duration(summary, summary.Week);
        TotalText = PlayTimeText.Duration(summary, summary.Total);
        ComparisonText = PlayTimeText.Comparison(summary.Week, summary.PreviousWeek);

        Rebuild();
    }

    private void Move(int step)
    {
        if (_snapshot is not { } snapshot || _anchor is not { } anchor)
        {
            return;
        }

        var moved = PlayTimeChart.Move(Period, anchor, step);
        _anchor = moved > snapshot.Today ? snapshot.Today : moved;
        _selectedDay = null;
        Rebuild();
    }

    private void Rebuild()
    {
        if (_snapshot is not { } snapshot || _anchor is not { } anchor)
        {
            return;
        }

        var today = snapshot.Today;
        var daily = snapshot.Daily();
        var chart = PlayTimeChart.Build(daily, Period, anchor, today);

        Chart = chart;
        Heatmap = PlayTimeHeatmap.Build(daily, today, PlayTimeHeatmap.MaxWeeks);
        RangeText = PlayTimeText.Range(Period, chart.First, chart.Last);
        AverageText = chart.Average is { } average && average >= TimeSpan.FromMinutes(1)
            ? $"日均 {PlayTimeText.Short(average)}"
            : "";
        CanGoNext = chart.Last < today;
        RebuildWeek(snapshot, anchor);
    }

    // 时间轴和它对应的那一周
    private void RebuildWeek(PlayTimeSnapshot snapshot, DateOnly anchor)
    {
        var monday = PlayTimeChart.WeekStart(anchor);
        Selection = IsMonth ? new ChartSelection(monday, _selectedDay, snapshot.Today) : null;
        Timeline = PlayTimeTimeline.Build(snapshot, monday, _selectedDay);
        TimelineRangeText = PlayTimeText.Range(ChartPeriod.Week, monday, monday.AddDays(6));
        CanGoToCurrent = !PlayTimeChart.IsCurrent(Period, anchor, snapshot.Today);
    }
}