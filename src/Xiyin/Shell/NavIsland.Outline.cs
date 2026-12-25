using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using CompositionMappingMode = Microsoft.UI.Composition.CompositionMappingMode;
using CompositionObject = Microsoft.UI.Composition.CompositionObject;
using GradientBrush = Microsoft.UI.Composition.CompositionLinearGradientBrush;

namespace Xiyin.Shell;

// 灵动岛底板的底色、描边和投影：画在合成层上，跟着裁剪形状一起变形
public sealed partial class NavIsland
{
    private const float ShellHeight = 140;

    private readonly List<(GradientStop Stop, long Token)> _watchedStops = [];
    private GradientBrush? _fill;
    private GradientBrush? _stroke;

    private void Plate_Loaded(object sender, RoutedEventArgs e)
    {
        if (_fill is not null)
        {
            return;
        }

        _fill = CreateGradient();
        _stroke = CreateGradient();
        DrawPlate(_fill, _stroke);
        PlateShadow.Follow(_shape);

        PlateSource.RegisterPropertyChangedCallback(Border.BackgroundProperty, (_, _) => WatchFill());
        PlateSource.RegisterPropertyChangedCallback(Border.BorderBrushProperty, (_, _) => CopyStops(PlateSource.BorderBrush, _stroke));
        WatchFill();
        CopyStops(PlateSource.BorderBrush, _stroke);
    }

    // 从当前形状的顶部渐变到底部
    private GradientBrush CreateGradient()
    {
        var brush = _shape.Compositor.CreateLinearGradientBrush();
        brush.MappingMode = CompositionMappingMode.Absolute;
        FollowShape(brush, "StartPoint", "Vector2(0, s.Offset.Y)");
        FollowShape(brush, "EndPoint", "Vector2(0, s.Offset.Y + s.Size.Y)");
        return brush;
    }

    // 底色用裁剪形状本身，描边往里缩半像素
    private void DrawPlate(GradientBrush fill, GradientBrush stroke)
    {
        var compositor = _shape.Compositor;

        var body = compositor.CreateSpriteShape(_shape);
        body.FillBrush = fill;

        var outline = compositor.CreateRoundedRectangleGeometry();
        FollowShape(outline, "Size", "s.Size - Vector2(1, 1)");
        FollowShape(outline, "Offset", "s.Offset + Vector2(0.5, 0.5)");
        FollowShape(outline, "CornerRadius", "s.CornerRadius - Vector2(0.5, 0.5)");
        var edge = compositor.CreateSpriteShape(outline);
        edge.StrokeBrush = stroke;
        edge.StrokeThickness = 1;

        var visual = compositor.CreateShapeVisual();
        visual.Size = new Vector2(FullWidth, ShellHeight);
        visual.Shapes.Add(body);
        visual.Shapes.Add(edge);
        ElementCompositionPreview.SetElementChildVisual(Plate, visual);
    }

    private void FollowShape(CompositionObject target, string property, string expression)
    {
        var animation = _shape.Compositor.CreateExpressionAnimation(expression);
        animation.SetReferenceParameter("s", _shape);
        target.StartAnimation(property, animation);
    }

    // 底色取自 XiyinFloatingBrush：换主题色时跟着渐变，切换深浅主题时换画刷
    private void WatchFill()
    {
        foreach (var (stop, token) in _watchedStops)
        {
            stop.UnregisterPropertyChangedCallback(GradientStop.ColorProperty, token);
        }

        _watchedStops.Clear();
        if (PlateSource.Background is LinearGradientBrush source)
        {
            foreach (var stop in source.GradientStops)
            {
                var token = stop.RegisterPropertyChangedCallback(GradientStop.ColorProperty, (_, _) => CopyStops(PlateSource.Background, _fill));
                _watchedStops.Add((stop, token));
            }
        }

        CopyStops(PlateSource.Background, _fill);
    }

    private static void CopyStops(Brush? source, GradientBrush? target)
    {
        if (target is null || source is not LinearGradientBrush gradient)
        {
            return;
        }

        target.ColorStops.Clear();
        foreach (var stop in gradient.GradientStops)
        {
            target.ColorStops.Add(target.Compositor.CreateColorGradientStop((float)stop.Offset, stop.Color));
        }
    }
}
