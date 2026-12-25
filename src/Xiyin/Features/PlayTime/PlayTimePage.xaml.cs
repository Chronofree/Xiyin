using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Core.PlayTime;
using Xiyin.Themes;

namespace Xiyin.Features.PlayTime;

public sealed partial class PlayTimePage : Page
{
    public PlayTimeViewModel ViewModel { get; } = App.Services.GetRequiredService<PlayTimeViewModel>();

    private ChartPeriod? _shownPeriod;
    private DateOnly? _shownFirst;
    private DateOnly? _shownWeek;

    public PlayTimePage()
    {
        InitializeComponent();
        DailyChart.DayClicked += ViewModel.SelectDay;

        Loaded += (_, _) =>
        {
            ViewModel.PropertyChanged += OnViewModelPropertyChanged;
            ViewModel.Activate();
            RememberChart();
            PlayEnter();
        };
        Unloaded += (_, _) =>
        {
            ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            ViewModel.Deactivate();
        };
    }

    private void PeriodBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) =>
        ViewModel.SetPeriod(sender.SelectedItem == MonthItem ? ChartPeriod.Month : ChartPeriod.Week);

    public double Dim(bool enabled) => Dimming.Unless(enabled);

    // 数字和两张卡片依次进场
    private void PlayEnter()
    {
        UIElement[] parts = [StatsPanel, ChartCard, CalendarCard];
        for (var i = 0; i < parts.Length; i++)
        {
            MotionHelper.PlayCardEnter(parts[i], Motion.CardStagger * i);
        }
    }

    private DateOnly? TimelineWeek => ViewModel.Timeline.Count > 0 ? ViewModel.Timeline[0].Day : null;

    // 翻页时图表和时间轴一起滑入，只换了周时时间轴单独滑入；切换周 / 月由柱状图自己播放长出动画
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 时间轴在柱状图之后更新，这时两边都是新的
        if (e.PropertyName != nameof(PlayTimeViewModel.Timeline) || ViewModel.Chart is not { } chart)
        {
            return;
        }

        if (_shownPeriod == ViewModel.Period && _shownFirst is { } first)
        {
            if (chart.First != first)
            {
                MotionHelper.PlaySlideIn(ChartsGrid, chart.First > first ? 1 : -1);
            }
            else if (_shownWeek is { } shown && TimelineWeek is { } week && week != shown)
            {
                MotionHelper.PlaySlideIn(WeekTimeline, week > shown ? 1 : -1);
            }
        }

        RememberChart();
    }

    private void RememberChart()
    {
        _shownPeriod = ViewModel.Period;
        _shownFirst = ViewModel.Chart?.First;
        _shownWeek = TimelineWeek;
    }
}