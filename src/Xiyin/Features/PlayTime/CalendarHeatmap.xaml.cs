using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Core.PlayTime;

namespace Xiyin.Features.PlayTime;

public sealed partial class CalendarHeatmap : UserControl
{
    private const double MinStep = 28;
    private const double Gap = 3;
    private const double DayLabelWidth = 24;

    // 月份标签最宽占几列（“2027年1月”）
    private const int MonthLabelWeeks = 3;

    private static readonly TimeSpan ResizeDelay = TimeSpan.FromMilliseconds(150);

    // 档位 1 到 4 的透明度
    private static readonly double[] LevelOpacity = [1, 0.45, 0.65, 0.85, 1];

    private static readonly string[] DayNames = ["一", "", "三", "", "五", "", ""];

    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data),
        typeof(HeatmapData),
        typeof(CalendarHeatmap),
        new PropertyMetadata(null, (d, e) => ((CalendarHeatmap)d).OnDataChanged((HeatmapData?)e.NewValue)));

    private int _resizeVersion;
    private HeatmapData? _data;
    private int _visibleWeeks = PlayTimeHeatmap.Weeks;
    private double _step = MinStep;

    public CalendarHeatmap()
    {
        InitializeComponent();
        BuildDayLabels();
        BuildLegend();

        SizeChanged += OnSizeChanged;
    }

    public HeatmapData? Data
    {
        get => (HeatmapData?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    private void OnDataChanged(HeatmapData? data)
    {
        _data = data;
        Render();
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.PreviousSize.Width == 0)
        {
            UpdateVisibleWeeks(e.NewSize.Width);
            return;
        }

        _ = UpdateAfterResizeAsync(++_resizeVersion);
    }

    private async Task UpdateAfterResizeAsync(int version)
    {
        await Task.Delay(ResizeDelay);
        if (version == _resizeVersion && IsLoaded)
        {
            UpdateVisibleWeeks(ActualWidth);
        }
    }

    private void UpdateVisibleWeeks(double width)
    {
        var available = width - DayLabelWidth;
        var weeks = Math.Max(1, (int)(available / MinStep));
        if (_data is not null)
        {
            weeks = Math.Min(weeks, _data.Weeks);
        }

        var step = Math.Max(MinStep, available / weeks);
        if (weeks != _visibleWeeks)
        {
            _visibleWeeks = weeks;
            _step = step;
            Render();
        }
        else if (Math.Abs(step - _step) > 0.5)
        {
            _step = step;
            ResizeCells();
        }
    }

    private void ResizeCells()
    {
        var length = new GridLength(_step);
        foreach (var row in Cells.RowDefinitions)
        {
            row.Height = length;
        }

        foreach (var row in DayLabels.RowDefinitions)
        {
            row.Height = length;
        }
    }

    private void Render()
    {
        Cells.Children.Clear();
        Cells.ColumnDefinitions.Clear();
        Cells.RowDefinitions.Clear();
        Months.Children.Clear();
        Months.ColumnDefinitions.Clear();

        if (_data is null)
        {
            return;
        }

        var data = PlayTimeHeatmap.TakeLast(_data, _visibleWeeks);

        for (var week = 0; week < data.Weeks; week++)
        {
            Cells.ColumnDefinitions.Add(new ColumnDefinition());
            Months.ColumnDefinitions.Add(new ColumnDefinition());
        }

        for (var row = 0; row < 7; row++)
        {
            Cells.RowDefinitions.Add(new RowDefinition { Height = new GridLength(_step) });
        }

        for (var i = 0; i < data.Cells.Count; i++)
        {
            if (data.Cells[i] is { } cell)
            {
                AddCell(cell, i / 7, i % 7);
            }
        }

        foreach (var month in data.Months)
        {
            var label = new TextBlock
            {
                Text = MonthText(data.First, month),
                Style = (Style)Resources["AxisTextStyle"],
                VerticalAlignment = VerticalAlignment.Top,
            };
            Grid.SetColumn(label, month.Week);
            Grid.SetColumnSpan(label, Math.Min(4, data.Weeks - month.Week));

            // 靠近右边放不下时，改为和最后一列右对齐
            if (month.Month == 1 && data.Weeks - month.Week < MonthLabelWeeks && data.Weeks >= MonthLabelWeeks)
            {
                Grid.SetColumn(label, data.Weeks - MonthLabelWeeks);
                Grid.SetColumnSpan(label, MonthLabelWeeks);
                label.HorizontalAlignment = HorizontalAlignment.Right;
            }

            Months.Children.Add(label);
        }
    }

    private static string MonthText(DateOnly first, HeatmapMonth month)
    {
        if (month.Month != 1)
        {
            return $"{month.Month}月";
        }

        var year = first.AddDays(7 * month.Week + 6).Year;
        return $"{year}年1月";
    }

    private void AddCell(HeatCell cell, int week, int row)
    {
        var square = CreateSquare(cell.Level);
        square.Margin = new Thickness(Gap / 2);
        ToolTipService.SetToolTip(square, PlayTimeText.DayTooltip(cell.Day, cell.Duration));
        Grid.SetColumn(square, week);
        Grid.SetRow(square, row);
        Cells.Children.Add(square);

        if (cell.IsToday)
        {
            var ring = new Border
            {
                Style = (Style)Resources["TodayRingStyle"],
                Margin = new Thickness(Gap / 2),
            };
            Grid.SetColumn(ring, week);
            Grid.SetRow(ring, row);
            Cells.Children.Add(ring);
        }
    }

    private Border CreateSquare(int level) => new()
    {
        Style = (Style)Resources[level == 0 ? "EmptyCellStyle" : "FilledCellStyle"],
        Opacity = LevelOpacity[level],
    };

    private void BuildDayLabels()
    {
        for (var row = 0; row < 7; row++)
        {
            DayLabels.RowDefinitions.Add(new RowDefinition { Height = new GridLength(_step) });
            var label = new TextBlock { Text = DayNames[row], Style = (Style)Resources["AxisTextStyle"] };
            Grid.SetRow(label, row);
            DayLabels.Children.Add(label);
        }
    }

    private void BuildLegend()
    {
        Legend.Children.Add(new TextBlock { Text = "少", Style = (Style)Resources["AxisTextStyle"], Margin = new Thickness(0, 0, 2, 0) });
        for (var level = 0; level <= 4; level++)
        {
            var square = CreateSquare(level);
            square.Width = 12;
            square.Height = 12;
            square.CornerRadius = new CornerRadius(3);
            Legend.Children.Add(square);
        }

        Legend.Children.Add(new TextBlock { Text = "多", Style = (Style)Resources["AxisTextStyle"], Margin = new Thickness(2, 0, 0, 0) });
    }
}