using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Xiyin.Themes;

namespace Xiyin.Controls;

// 表示比例的细条，高度由使用的地方定；调用 PlayAll 时从旧长度变到新长度
public sealed partial class DataBar : UserControl
{
    private const double MinChange = 0.001;

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(DataBar), new PropertyMetadata(0.0, (d, _) => ((DataBar)d).Place()));

    public static readonly DependencyProperty FromProperty = DependencyProperty.Register(
        nameof(From), typeof(double), typeof(DataBar), new PropertyMetadata(0.0));

    public static readonly DependencyProperty BarOpacityProperty = DependencyProperty.Register(
        nameof(BarOpacity), typeof(double), typeof(DataBar), new PropertyMetadata(1.0));

    public static readonly DependencyProperty BarBrushProperty = DependencyProperty.Register(
        nameof(BarBrush), typeof(Brush), typeof(DataBar), new PropertyMetadata(null));

    private readonly CompositionRoundedRectangleGeometry _shape;
    private Vector2 _size;

    public DataBar()
    {
        InitializeComponent();

        var visual = ElementCompositionPreview.GetElementVisual(Bar);
        _shape = visual.Compositor.CreateRoundedRectangleGeometry();
        visual.Clip = visual.Compositor.CreateGeometricClip(_shape);
        SizeChanged += (_, _) => Resize();
    }

    // 长度，0 到 1
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    // 变化前的长度，0 到 1
    public double From
    {
        get => (double)GetValue(FromProperty);
        set => SetValue(FromProperty, value);
    }

    public double BarOpacity
    {
        get => (double)GetValue(BarOpacityProperty);
        set => SetValue(BarOpacityProperty, value);
    }

    // 不指定时用主题色
    public Brush? BarBrush
    {
        get => (Brush?)GetValue(BarBrushProperty);
        set => SetValue(BarBrushProperty, value);
    }

    // root 里的条一起变化；先排好版，才有宽度可算
    public static void PlayAll(UIElement root)
    {
        if (!MotionHelper.AnimationsEnabled)
        {
            return;
        }

        root.UpdateLayout();
        PlayInside(root);
    }

    private static void PlayInside(DependencyObject parent)
    {
        if (parent is DataBar bar)
        {
            bar.Play();
            return;
        }

        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            PlayInside(VisualTreeHelper.GetChild(parent, i));
        }
    }

    private void Play()
    {
        Resize();
        if (_size.X > 0 && Math.Abs(Value - From) >= MinChange)
        {
            MotionHelper.PlayStretch(_shape, SizeOf(From), SizeOf(Value));
        }
    }

    // 大小没变时不处理，免得打断正在播放的动画
    private void Resize()
    {
        var size = new Vector2((float)ActualWidth, (float)ActualHeight);
        if (_size == size)
        {
            return;
        }

        _size = size;
        var radius = _size.Y / 2;
        Track.CornerRadius = new CornerRadius(radius);
        _shape.CornerRadius = new Vector2(radius);
        Place();
    }

    private void Place()
    {
        _shape.StopAnimation("Size");
        _shape.Size = SizeOf(Value);
    }

    private Vector2 SizeOf(double value) => new(_size.X * (float)Math.Clamp(value, 0, 1), _size.Y);
}
