using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Xiyin.Core.PlayTime;
using Xiyin.Themes;

namespace Xiyin.Features.PlayTime;

public sealed partial class BarChart : UserControl
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data),
        typeof(ChartData),
        typeof(BarChart),
        new PropertyMetadata(null, (d, e) => ((BarChart)d).OnDataChanged((ChartData?)e.OldValue, (ChartData?)e.NewValue)));

    public BarChart()
    {
        InitializeComponent();
        AverageLine.StrokeDashArray = new DoubleCollection { 4, 3 };
        Plot.SizeChanged += (_, _) => LayoutOverlay();
    }

    public ChartData? Data
    {
        get => (ChartData?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    private void OnDataChanged(ChartData? before, ChartData? after)
    {
        // 第一次显示或切换周 / 月时长出；同一周期翻页由页面负责滑入
        var animate = after is not null && (before is null || IsWeek(before) != IsWeek(after));
        Build(after, animate);
    }

    private void Build(ChartData? data, bool animate)
    {
        Bars.Children.Clear();
        Bars.ColumnDefinitions.Clear();
        XAxis.Children.Clear();
        XAxis.ColumnDefinitions.Clear();

        if (data is not null)
        {
            var isWeek = IsWeek(data);
            var stagger = TimeSpan.FromMilliseconds(Math.Min(Motion.Stagger.TotalMilliseconds, 300.0 / data.Bars.Count));

            for (var i = 0; i < data.Bars.Count; i++)
            {
                var bar = data.Bars[i];
                Bars.ColumnDefinitions.Add(new ColumnDefinition());
                XAxis.ColumnDefinitions.Add(new ColumnDefinition());

                var column = CreateColumn(bar, data.Scale.MaxHours, isWeek, animate ? stagger * i : null);
                Grid.SetColumn(column, i);
                Bars.Children.Add(column);

                var label = CreateLabel(bar, isWeek);
                Grid.SetColumn(label, i);
                XAxis.Children.Add(label);
            }
        }

        LayoutOverlay();
    }

    private static bool IsWeek(ChartData data) => data.Bars.Count <= 7;

    private Grid CreateColumn(ChartBar bar, double maxHours, bool isWeek, TimeSpan? delay)
    {
        var column = new Grid { Background = new SolidColorBrush(Colors.Transparent) };
        if (bar.IsFuture)
        {
            return column;
        }

        ToolTipService.SetToolTip(column, PlayTimeText.DayTooltip(bar.Day, bar.Duration));
        if (bar.Duration <= TimeSpan.Zero)
        {
            return column;
        }

        var ratio = Math.Min(bar.Duration.TotalHours / maxHours, 1);
        column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1 - ratio, GridUnitType.Star) });
        column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(ratio, GridUnitType.Star) });

        var radius = isWeek ? 6 : 3;
        var normalOpacity = bar.IsToday ? 1.0 : 0.55;
        var rect = new Border
        {
            Style = (Style)Resources["BarStyle"],
            MaxWidth = isWeek ? 40 : 14,
            MinHeight = 2,
            Margin = new Thickness(isWeek ? 0 : 2, 0, isWeek ? 0 : 2, 0),
            CornerRadius = new CornerRadius(radius, radius, 0, 0),
            Opacity = normalOpacity,
        };
        Grid.SetRow(rect, 1);
        column.Children.Add(rect);

        column.PointerEntered += (_, _) => rect.Opacity = 1;
        column.PointerExited += (_, _) => rect.Opacity = normalOpacity;

        if (delay is { } wait)
        {
            MotionHelper.PlayGrow(rect, wait);
        }

        return column;
    }

    private TextBlock CreateLabel(ChartBar bar, bool isWeek) => new()
    {
        Text = isWeek ? PlayTimeText.Weekday(bar.Day) : bar.Day.Day.ToString(),
        Style = (Style)Resources[bar.IsToday ? "TodayTextStyle" : "AxisTextStyle"],
        TextAlignment = TextAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
        Opacity = bar.IsFuture ? 0.7 : 1,
    };

    private void LayoutOverlay()
    {
        GridLines.Children.Clear();
        YAxis.Children.Clear();
        AverageLine.Visibility = Visibility.Collapsed;

        var data = Data;
        var width = Plot.ActualWidth;
        var height = Plot.ActualHeight;
        if (data is null || height <= 0)
        {
            return;
        }

        var max = data.Scale.MaxHours;
        for (var hours = 0.0; hours <= max + 0.001; hours += data.Scale.StepHours)
        {
            var y = Math.Min(height * (1 - hours / max), height - 1);
            GridLines.Children.Add(new Border
            {
                Style = (Style)Resources["GridLineStyle"],
                Margin = new Thickness(0, y, 0, 0),
            });
            YAxis.Children.Add(new TextBlock
            {
                Text = hours >= max - 0.001 ? $"{hours} 小时" : $"{hours}",
                Style = (Style)Resources["AxisTextStyle"],
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, y - 8, 0, 0),
            });
        }

        if (data.Average is { } average && average >= TimeSpan.FromMinutes(1))
        {
            var y = height * (1 - Math.Min(average.TotalHours / max, 1));
            AverageLine.X1 = 0;
            AverageLine.X2 = width;
            AverageLine.Y1 = y;
            AverageLine.Y2 = y;
            AverageLine.Visibility = Visibility.Visible;
        }
    }
}