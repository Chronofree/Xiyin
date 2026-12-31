using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Xiyin.Themes;
using Color = Windows.UI.Color;

namespace Xiyin.Controls;

// 圆角矩形投影：放在按钮模板最下面，大小和圆角跟着按钮；也可以跟随指定的形状（灵动岛）
public sealed partial class SoftShadow : Canvas
{
    private const float RestBlur = 8f;
    private const float RestOffset = 2f;
    private const float LargeBlur = 24f;
    private const float LargeOffset = 6f;
    private const float PressedBlur = 3f;
    private const float PressedOffset = 1f;

    public static readonly DependencyProperty ShadowColorProperty = DependencyProperty.Register(
        nameof(ShadowColor), typeof(Color), typeof(SoftShadow),
        new PropertyMetadata(Colors.Transparent, (d, _) => ((SoftShadow)d).UpdateColor()));

    public static readonly DependencyProperty IsPressedProperty = DependencyProperty.Register(
        nameof(IsPressed), typeof(bool), typeof(SoftShadow),
        new PropertyMetadata(false, (d, _) => ((SoftShadow)d).UpdateDepth()));

    // 四角不同时取最大的
    public static readonly DependencyProperty CornersProperty = DependencyProperty.Register(
        nameof(Corners), typeof(CornerRadius), typeof(SoftShadow),
        new PropertyMetadata(new CornerRadius(15), (d, _) => ((SoftShadow)d).UpdateCorners()));

    // 大而淡的投影，用于信息卡和展开的导航
    public static readonly DependencyProperty IsLargeProperty = DependencyProperty.Register(
        nameof(IsLarge), typeof(bool), typeof(SoftShadow),
        new PropertyMetadata(false, (d, _) => ((SoftShadow)d).ApplyRestDepth()));

    // 写在按钮上：这个按钮不要投影
    public static readonly DependencyProperty IsSuppressedProperty = DependencyProperty.RegisterAttached(
        "IsSuppressed", typeof(bool), typeof(SoftShadow), new PropertyMetadata(false));

    private readonly CompositionRoundedRectangleGeometry _pill;
    private readonly CompositionSpriteShape _sprite;
    private readonly ShapeVisual _shape;
    private readonly CompositionVisualSurface _surface;
    private readonly DropShadow _shadow;
    private readonly SpriteVisual _caster;

    public SoftShadow()
    {
        IsHitTestVisible = false;
        var compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;

        _pill = compositor.CreateRoundedRectangleGeometry();
        _sprite = compositor.CreateSpriteShape(_pill);
        _sprite.FillBrush = compositor.CreateColorBrush(Colors.Black);
        _shape = compositor.CreateShapeVisual();
        _shape.Shapes.Add(_sprite);

        // 形状画到一张图上，当作投影的轮廓
        _surface = compositor.CreateVisualSurface();
        _surface.SourceVisual = _shape;
        _shadow = compositor.CreateDropShadow();
        _shadow.Mask = compositor.CreateSurfaceBrush(_surface);
        ApplyRestDepth();
        _shadow.Color = Colors.Transparent;
        _caster = compositor.CreateSpriteVisual();
        _caster.Shadow = _shadow;
        ElementCompositionPreview.SetElementChildVisual(this, _caster);

        SizeChanged += (_, e) => Resize(new Vector2((float)e.NewSize.Width, (float)e.NewSize.Height));
        Loaded += (_, _) => HideWhenSuppressed();
    }

    public Color ShadowColor
    {
        get => (Color)GetValue(ShadowColorProperty);
        set => SetValue(ShadowColorProperty, value);
    }

    public bool IsPressed
    {
        get => (bool)GetValue(IsPressedProperty);
        set => SetValue(IsPressedProperty, value);
    }

    public CornerRadius Corners
    {
        get => (CornerRadius)GetValue(CornersProperty);
        set => SetValue(CornersProperty, value);
    }

    public bool IsLarge
    {
        get => (bool)GetValue(IsLargeProperty);
        set => SetValue(IsLargeProperty, value);
    }

    public static bool GetIsSuppressed(DependencyObject element) => (bool)element.GetValue(IsSuppressedProperty);

    public static void SetIsSuppressed(DependencyObject element, bool value) => element.SetValue(IsSuppressedProperty, value);

    // 投影跟随这个形状，形状变化时一起变
    public void Follow(CompositionRoundedRectangleGeometry geometry) => _sprite.Geometry = geometry;

    private void Resize(Vector2 size)
    {
        _pill.Size = size;
        UpdateCorners();
        _shape.Size = size;
        _surface.SourceSize = size;
        _caster.Size = size;
    }

    private void UpdateCorners()
    {
        var c = Corners;
        var radius = (float)Math.Max(Math.Max(c.TopLeft, c.TopRight), Math.Max(c.BottomLeft, c.BottomRight));
        _pill.CornerRadius = new Vector2(Math.Min(radius, Math.Min(_pill.Size.X, _pill.Size.Y) / 2));
    }

    private void ApplyRestDepth()
    {
        _shadow.BlurRadius = IsLarge ? LargeBlur : RestBlur;
        _shadow.Offset = new Vector3(0, IsLarge ? LargeOffset : RestOffset, 0);
    }

    private void UpdateColor() => _shadow.Color = ShadowColor;

    private void UpdateDepth()
    {
        var blur = IsPressed ? PressedBlur : IsLarge ? LargeBlur : RestBlur;
        var offset = new Vector3(0, IsPressed ? PressedOffset : IsLarge ? LargeOffset : RestOffset, 0);
        if (!MotionHelper.AnimationsEnabled)
        {
            _shadow.StopAnimation("BlurRadius");
            _shadow.StopAnimation("Offset");
            _shadow.BlurRadius = blur;
            _shadow.Offset = offset;
            return;
        }

        var blurTo = _shadow.Compositor.CreateScalarKeyFrameAnimation();
        blurTo.InsertKeyFrame(1f, blur);
        blurTo.Duration = Motion.Press;
        _shadow.StartAnimation("BlurRadius", blurTo);

        var offsetTo = _shadow.Compositor.CreateVector3KeyFrameAnimation();
        offsetTo.InsertKeyFrame(1f, offset);
        offsetTo.Duration = Motion.Press;
        _shadow.StartAnimation("Offset", offsetTo);
    }

    // 模板里的上两层就是按钮
    private void HideWhenSuppressed()
    {
        if (VisualTreeHelper.GetParent(this) is { } root
            && VisualTreeHelper.GetParent(root) is Button button
            && GetIsSuppressed(button))
        {
            Visibility = Visibility.Collapsed;
        }
    }
}
