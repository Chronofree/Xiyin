using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;
using Xiyin.Core.Windowing;

namespace Xiyin.Features.Gacha;

public sealed partial class BalancedRowLayout : NonVirtualizingLayout
{
    private readonly List<double> _rowHeights = [];
    private IReadOnlyList<int> _rows = Array.Empty<int>();

    public double MinItemWidth { get; set; } = 196;

    public double ColumnSpacing { get; set; } = 12;

    public double RowSpacing { get; set; } = 12;

    protected override Size MeasureOverride(NonVirtualizingLayoutContext context, Size availableSize)
    {
        var children = context.Children;
        _rows = BalancedRows.Split(children.Count, availableSize.Width, MinItemWidth, ColumnSpacing);
        _rowHeights.Clear();

        var width = double.IsFinite(availableSize.Width)
            ? availableSize.Width
            : children.Count * (MinItemWidth + ColumnSpacing) - ColumnSpacing;

        var index = 0;
        var total = 0.0;
        foreach (var count in _rows)
        {
            var itemWidth = BalancedRows.ItemWidth(count, width, ColumnSpacing);
            var rowHeight = 0.0;
            for (var i = 0; i < count; i++, index++)
            {
                children[index].Measure(new Size(itemWidth, double.PositiveInfinity));
                rowHeight = Math.Max(rowHeight, children[index].DesiredSize.Height);
            }

            _rowHeights.Add(rowHeight);
            total += rowHeight;
        }

        total += Math.Max(0, _rows.Count - 1) * RowSpacing;
        return new Size(Math.Max(0, width), total);
    }

    protected override Size ArrangeOverride(NonVirtualizingLayoutContext context, Size finalSize)
    {
        var children = context.Children;
        var index = 0;
        var y = 0.0;

        for (var row = 0; row < _rows.Count; row++)
        {
            var itemWidth = BalancedRows.ItemWidth(_rows[row], finalSize.Width, ColumnSpacing);
            var x = 0.0;
            for (var i = 0; i < _rows[row]; i++, index++)
            {
                children[index].Arrange(new Rect(x, y, itemWidth, _rowHeights[row]));
                x += itemWidth + ColumnSpacing;
            }

            y += _rowHeights[row] + RowSpacing;
        }

        return finalSize;
    }
}