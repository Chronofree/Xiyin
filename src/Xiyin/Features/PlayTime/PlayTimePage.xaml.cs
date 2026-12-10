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

    public PlayTimePage()
    {
        InitializeComponent();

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

    // 同一周期里翻页时，图表和时间轴从翻页方向滑入；切换周 / 月由柱状图自己播放长出动画
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PlayTimeViewModel.Chart) || ViewModel.Chart is not { } chart)
        {
            return;
        }

        if (_shownPeriod == ViewModel.Period && _shownFirst is { } first && chart.First != first)
        {
            MotionHelper.PlaySlideIn(ChartsGrid, chart.First > first ? 1 : -1);
        }

        RememberChart();
    }

    private void RememberChart()
    {
        _shownPeriod = ViewModel.Period;
        _shownFirst = ViewModel.Chart?.First;
    }
}