using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Xiyin.Core.Resource;

namespace Xiyin.Controls;

// 灵动岛和主页预下载按钮共用的进度环
public sealed partial class TaskRing : UserControl
{
    private const double Center = 9;
    private const double Radius = 7.5;

    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(
        nameof(Fraction), typeof(double), typeof(TaskRing), new PropertyMetadata(0d, (d, _) => ((TaskRing)d).Update()));

    public static readonly DependencyProperty StatusProperty = DependencyProperty.Register(
        nameof(Status), typeof(ResourceTaskStatus), typeof(TaskRing), new PropertyMetadata(ResourceTaskStatus.Running, (d, _) => ((TaskRing)d).Update()));

    public TaskRing()
    {
        InitializeComponent();
        Update();
    }

    /// <summary>0–1</summary>
    public double Fraction
    {
        get => (double)GetValue(FractionProperty);
        set => SetValue(FractionProperty, value);
    }

    public ResourceTaskStatus Status
    {
        get => (ResourceTaskStatus)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    private void Update()
    {
        var arc = Status switch
        {
            ResourceTaskStatus.Failed => FailedArc,
            ResourceTaskStatus.Paused => PausedArc,
            _ => RunningArc,
        };

        foreach (var path in new[] { RunningArc, PausedArc, FailedArc })
        {
            path.Visibility = path == arc ? Visibility.Visible : Visibility.Collapsed;
        }

        arc.Data = ArcGeometry(Status == ResourceTaskStatus.Failed ? 1 : Math.Clamp(Fraction, 0, 1));
    }

    // 从正上方顺时针画到 fraction 处
    private static Geometry? ArcGeometry(double fraction)
    {
        if (fraction <= 0.001)
        {
            return null;
        }

        if (fraction >= 0.999)
        {
            return new EllipseGeometry
            {
                Center = new Point(Center, Center),
                RadiusX = Radius,
                RadiusY = Radius,
            };
        }

        var angle = fraction * 2 * Math.PI;
        var figure = new PathFigure { StartPoint = new Point(Center, Center - Radius), IsClosed = false };
        figure.Segments.Add(new ArcSegment
        {
            Point = new Point(Center + Radius * Math.Sin(angle), Center - Radius * Math.Cos(angle)),
            Size = new Size(Radius, Radius),
            IsLargeArc = angle > Math.PI,
            SweepDirection = SweepDirection.Clockwise,
        });

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }
}
