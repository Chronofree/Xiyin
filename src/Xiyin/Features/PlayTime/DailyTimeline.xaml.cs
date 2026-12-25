using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Core.PlayTime;

namespace Xiyin.Features.PlayTime;

public sealed partial class DailyTimeline : UserControl
{
    private const double RowHeight = 30;
    private const double LabelWidth = 80;
    private const double MinSegmentWidth = 3;

    private static readonly string[] Hours = ["04", "08", "12", "16", "20", "00", "04"];

    public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(
        nameof(Rows),
        typeof(IReadOnlyList<TimelineRow>),
        typeof(DailyTimeline),
        new PropertyMetadata(null, (d, e) => ((DailyTimeline)d).Build((IReadOnlyList<TimelineRow>?)e.NewValue)));

    public DailyTimeline()
    {
        InitializeComponent();
        BuildAxis();
    }

    public IReadOnlyList<TimelineRow>? Rows
    {
        get => (IReadOnlyList<TimelineRow>?)GetValue(RowsProperty);
        set => SetValue(RowsProperty, value);
    }

    public TimeZoneInfo Zone { get; set; } = TimeZoneInfo.Local;

    private void BuildAxis()
    {
        for (var i = 0; i < Hours.Length - 1; i++)
        {
            Axis.Children.Add(At(i / 6.0, CreateText(Hours[i], "AxisTextStyle", new Thickness(-7, 0, 0, 0))));
        }

        var last = CreateText(Hours[^1], "AxisTextStyle", new Thickness(0, 0, -7, 0));
        last.HorizontalAlignment = HorizontalAlignment.Right;
        Axis.Children.Add(last);
    }

    private void Build(IReadOnlyList<TimelineRow>? rows)
    {
        RowsPanel.Children.Clear();
        if (rows is null)
        {
            return;
        }

        foreach (var row in rows)
        {
            RowsPanel.Children.Add(CreateRow(row));
        }
    }

    // 一行：日期 | 轨道
    private Grid CreateRow(TimelineRow row)
    {
        var grid = new Grid { Height = RowHeight, ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        if (row.IsSelected)
        {
            var mark = new Border { Style = GetStyle("SelectedRowStyle") };
            Grid.SetColumnSpan(mark, 2);
            grid.Children.Add(mark);
        }

        var style = row.IsSelected ? "SelectedTextStyle" : row.IsToday ? "TodayTextStyle" : "DayTextStyle";
        var label = CreateText(PlayTimeText.ShortDayLabel(row.Day), style);
        label.Opacity = row.IsFuture ? 0.7 : 1;
        grid.Children.Add(label);

        var track = CreateTrack(row);
        Grid.SetColumn(track, 1);
        grid.Children.Add(track);

        return grid;
    }

    private Grid CreateTrack(TimelineRow row)
    {
        var track = new Grid();

        if (!row.IsFuture)
        {
            track.Children.Add(Span(0, row.NowPosition ?? 1, new Border { Style = GetStyle("TrackStyle") }));
        }

        for (var i = 1; i < 6; i++)
        {
            track.Children.Add(At(i / 6.0, new Border { Style = GetStyle("TickStyle") }));
        }

        foreach (var segment in row.Segments)
        {
            var bar = new Border { Style = GetStyle("SegmentStyle") };
            ToolTipService.SetToolTip(bar, PlayTimeText.SessionTooltip(segment.Session, Zone, segment.IsLive));
            track.Children.Add(Span(segment.Start, segment.Length, bar, MinSegmentWidth));
        }

        if (row.NowPosition is { } now)
        {
            track.Children.Add(At(now, new Border { Style = GetStyle("NowLineStyle") }));
        }

        return track;
    }

    private static Grid Span(double start, double length, FrameworkElement element, double minWidth = 0)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(start, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(length, GridUnitType.Star), MinWidth = minWidth });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, 1 - start - length), GridUnitType.Star) });
        Grid.SetColumn(element, 1);
        grid.Children.Add(element);
        return grid;
    }

    private static Grid At(double position, FrameworkElement element)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(position, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - position, GridUnitType.Star) });
        Grid.SetColumn(element, 1);
        grid.Children.Add(element);
        return grid;
    }

    private TextBlock CreateText(string text, string style, Thickness margin = default) =>
        new() { Text = text, Style = GetStyle(style), Margin = margin };

    private Style GetStyle(string key) => (Style)Resources[key];
}