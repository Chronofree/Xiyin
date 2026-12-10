using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using CompositionMappingMode = Microsoft.UI.Composition.CompositionMappingMode;
using CompositionObject = Microsoft.UI.Composition.CompositionObject;
using GradientBrush = Microsoft.UI.Composition.CompositionLinearGradientBrush;

namespace Xiyin.Shell;

// 灵动岛底板的描边：画在合成层上，跟着裁剪形状一起变形
public sealed partial class NavIsland
{
    private const float ShellHeight = 140;

    private GradientBrush? _stroke;

    private void Plate_Loaded(object sender, RoutedEventArgs e)
    {
        if (_stroke is not null)
        {
            return;
        }

        _stroke = CreateOutline();
        StrokeSource.RegisterPropertyChangedCallback(Border.BorderBrushProperty, (_, _) => UpdateOutlineColors());
        UpdateOutlineColors();
    }

    // 和裁剪形状同步，往里缩半像素，上亮下暗
    private GradientBrush CreateOutline()
    {
        var compositor = _shape.Compositor;

        var outline = compositor.CreateRoundedRectangleGeometry();
        FollowShape(outline, "Size", "s.Size - Vector2(1, 1)");
        FollowShape(outline, "Offset", "s.Offset + Vector2(0.5, 0.5)");
        FollowShape(outline, "CornerRadius", "s.CornerRadius - Vector2(0.5, 0.5)");

        var stroke = compositor.CreateLinearGradientBrush();
        stroke.MappingMode = CompositionMappingMode.Absolute;
        FollowShape(stroke, "StartPoint", "Vector2(0, s.Offset.Y)");
        FollowShape(stroke, "EndPoint", "Vector2(0, s.Offset.Y + s.Size.Y)");

        var sprite = compositor.CreateSpriteShape(outline);
        sprite.StrokeBrush = stroke;
        sprite.StrokeThickness = 1;

        var visual = compositor.CreateShapeVisual();
        visual.Size = new Vector2(FullWidth, ShellHeight);
        visual.Shapes.Add(sprite);
        ElementCompositionPreview.SetElementChildVisual(Plate, visual);

        return stroke;
    }

    private void FollowShape(CompositionObject target, string property, string expression)
    {
        var animation = _shape.Compositor.CreateExpressionAnimation(expression);
        animation.SetReferenceParameter("s", _shape);
        target.StartAnimation(property, animation);
    }

    // 描边颜色取自 XiyinFloatingStrokeBrush，深浅主题切换时跟着换
    private void UpdateOutlineColors()
    {
        if (_stroke is null || StrokeSource.BorderBrush is not LinearGradientBrush source)
        {
            return;
        }

        _stroke.ColorStops.Clear();
        foreach (var stop in source.GradientStops)
        {
            _stroke.ColorStops.Add(_stroke.Compositor.CreateColorGradientStop((float)stop.Offset, stop.Color));
        }
    }
}
