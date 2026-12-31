using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Xiyin.Themes;

namespace Xiyin.Controls;

// 星球和星环：平时静止，IsOrbiting 时一颗光点沿星环绕行
public sealed partial class StarRing : UserControl
{
    // 和 XAML 里的形状一致
    private const double RingX = 23;
    private const double RingY = 5.5;
    private const double PlanetRadius = 7.5;
    private const double DotRadius = 1.7;

    public static readonly DependencyProperty ShowPlanetProperty = DependencyProperty.Register(
        nameof(ShowPlanet), typeof(bool), typeof(StarRing), new PropertyMetadata(true, (d, _) => ((StarRing)d).UpdatePlanet()));

    private TimeSpan? _lastFrame;
    private double _angle;
    private bool _isOrbiting;

    public StarRing()
    {
        InitializeComponent();
        ElementCompositionPreview.GetElementVisual(DotLayer).Opacity = 0f;
        PlaceDot();
        Unloaded += (_, _) => IsOrbiting = false;
    }

    // 文字太长时不画星球，只留星环
    public bool ShowPlanet
    {
        get => (bool)GetValue(ShowPlanetProperty);
        set => SetValue(ShowPlanetProperty, value);
    }

    public bool IsOrbiting
    {
        get => _isOrbiting;
        set
        {
            var orbiting = value && MotionHelper.AnimationsEnabled;
            if (orbiting == _isOrbiting)
            {
                return;
            }

            _isOrbiting = orbiting;
            _lastFrame = null;
            MotionHelper.FadeTo(DotLayer, orbiting ? 1f : 0f, Motion.Fast);
            if (orbiting)
            {
                CompositionTarget.Rendering += OnRendering;
            }
            else
            {
                CompositionTarget.Rendering -= OnRendering;
            }
        }
    }

    private void OnRendering(object? sender, object e)
    {
        if (e is not RenderingEventArgs frame)
        {
            return;
        }

        if (_lastFrame is { } last)
        {
            _angle = (_angle + (frame.RenderingTime - last) / Motion.RingTurn * Math.Tau) % Math.Tau;
            PlaceDot();
        }

        _lastFrame = frame.RenderingTime;
    }

    // 从左端出发，先经过后面，再从前面绕回来；转到星球后面时看不见
    private void PlaceDot()
    {
        var x = -RingX * Math.Cos(_angle);
        var y = -RingY * Math.Sin(_angle);
        Canvas.SetLeft(Dot, x - DotRadius);
        Canvas.SetTop(Dot, y - DotRadius);

        var behind = ShowPlanet && y < 0 && x * x + y * y < PlanetRadius * PlanetRadius;
        Dot.Opacity = behind ? 0 : 1;
    }

    private void UpdatePlanet()
    {
        Planet.Visibility = ShowPlanet ? Visibility.Visible : Visibility.Collapsed;
        HiddenPart.Visibility = ShowPlanet ? Visibility.Collapsed : Visibility.Visible;
    }
}
