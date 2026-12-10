using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Xiyin.Controls;

// 按内容宽度从左到右排列，放不下就换行
public sealed partial class WrapPanel : Panel
{
    public double HorizontalSpacing { get; set; } = 8;

    public double VerticalSpacing { get; set; } = 8;

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var child in Children)
        {
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        }

        var (width, height) = Layout(availableSize.Width, arrange: false);
        return new Size(double.IsInfinity(availableSize.Width) ? width : Math.Min(width, availableSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Layout(finalSize.Width, arrange: true);
        return finalSize;
    }

    private (double Width, double Height) Layout(double available, bool arrange)
    {
        double x = 0, y = 0, row = 0, width = 0;
        foreach (var child in Children)
        {
            var size = child.DesiredSize;
            if (size.Width <= 0)
            {
                continue;
            }

            if (x > 0 && x + size.Width > available)
            {
                y += row + VerticalSpacing;
                x = 0;
                row = 0;
            }

            if (arrange)
            {
                child.Arrange(new Rect(x, y, size.Width, size.Height));
            }

            width = Math.Max(width, x + size.Width);
            row = Math.Max(row, size.Height);
            x += size.Width + HorizontalSpacing;
        }

        return (width, y + row);
    }
}
