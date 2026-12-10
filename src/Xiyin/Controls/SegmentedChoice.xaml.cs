using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.System;
using Xiyin.Themes;

namespace Xiyin.Controls;

// 多选一：代替 RadioButtons，用法相同（选项 + 选中序号）
public sealed partial class SegmentedChoice : UserControl
{
    public static readonly DependencyProperty OptionsProperty = DependencyProperty.Register(
        nameof(Options), typeof(string), typeof(SegmentedChoice), new PropertyMetadata("", (d, _) => ((SegmentedChoice)d).Rebuild()));

    public static readonly DependencyProperty SelectedIndexProperty = DependencyProperty.Register(
        nameof(SelectedIndex), typeof(int), typeof(SegmentedChoice), new PropertyMetadata(-1, (d, _) => ((SegmentedChoice)d).SyncChecks()));

    private readonly string _group = Guid.NewGuid().ToString("N");
    private readonly List<RadioButton> _segments = [];
    private bool _syncing;
    private bool _placed;
    private bool _thumbVisible;
    private Storyboard? _slide;
    private Storyboard? _fade;

    public SegmentedChoice()
    {
        InitializeComponent();
        KeyDown += OnKeyDown;

        // 第一次排好版、文字宽度变化时直接放到位，不播动画
        Panel.SizeChanged += (_, _) => PlaceThumb(animate: false);
    }

    /// <summary>用户点选某一段后触发，程序改 SelectedIndex 时不触发</summary>
    public event EventHandler? Selected;

    /// <summary>选项文字，用英文逗号分隔</summary>
    public string Options
    {
        get => (string)GetValue(OptionsProperty);
        set => SetValue(OptionsProperty, value);
    }

    /// <summary>选中的序号，-1 表示都没选</summary>
    public int SelectedIndex
    {
        get => (int)GetValue(SelectedIndexProperty);
        set => SetValue(SelectedIndexProperty, value);
    }

    private void Rebuild()
    {
        Panel.Children.Clear();
        _segments.Clear();
        _placed = false;

        var style = (Style)Application.Current.Resources["XiyinSegmentStyle"];
        var options = Options.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < options.Length; i++)
        {
            var index = i;
            var segment = new RadioButton { Content = options[i], GroupName = _group, Style = style };
            segment.Checked += (_, _) => OnSegmentChecked(index);
            _segments.Add(segment);
            Panel.Children.Add(segment);
        }

        SyncChecks();
    }

    private void OnSegmentChecked(int index)
    {
        if (_syncing)
        {
            return;
        }

        SelectedIndex = index;
        Selected?.Invoke(this, EventArgs.Empty);
    }

    private void SyncChecks()
    {
        _syncing = true;
        for (var i = 0; i < _segments.Count; i++)
        {
            _segments[i].IsChecked = i == SelectedIndex;
        }

        _syncing = false;
        PlaceThumb(animate: _placed && MotionHelper.AnimationsEnabled);
    }

    // 底块放到选中的一段下面：已显示时滑过去，原来没选中时淡入，取消选中时淡出
    private void PlaceThumb(bool animate)
    {
        if (SelectedIndex < 0 || SelectedIndex >= _segments.Count)
        {
            FadeThumb(visible: false, animate);
            return;
        }

        var segment = _segments[SelectedIndex];
        if (segment.ActualWidth <= 0)
        {
            return;
        }

        double x = 0;
        for (var i = 0; i < SelectedIndex; i++)
        {
            x += _segments[i].ActualWidth + Panel.Spacing;
        }

        var width = segment.ActualWidth;
        var slide = animate && _thumbVisible;
        var fromX = ThumbOffset.X;
        var fromWidth = Thumb.ActualWidth > 0 ? Thumb.ActualWidth : width;

        // 先把目标值设为基础值，动画结束后停在这里
        _slide?.Stop();
        ThumbOffset.X = x;
        Thumb.Width = width;
        _placed = true;

        if (slide && (fromX != x || fromWidth != width))
        {
            _slide = new Storyboard();
            Add(_slide, ThumbOffset, "X", fromX, x, Motion.SegmentSlide, dependent: false);
            Add(_slide, Thumb, "Width", fromWidth, width, Motion.SegmentSlide, dependent: true);
            _slide.Begin();
        }

        FadeThumb(visible: true, animate);
    }

    private void FadeThumb(bool visible, bool animate)
    {
        if (_thumbVisible == visible)
        {
            return;
        }

        _thumbVisible = visible;
        var from = Thumb.Opacity;
        var to = visible ? 1.0 : 0.0;
        _fade?.Stop();
        Thumb.Opacity = to;
        if (animate)
        {
            _fade = new Storyboard();
            Add(_fade, Thumb, "Opacity", from, to, Motion.SegmentFade, dependent: false);
            _fade.Begin();
        }
    }

    // 动画结束后回到基础值（即目标值）
    private static void Add(Storyboard storyboard, DependencyObject target, string property, double from, double to, TimeSpan duration, bool dependent)
    {
        // 曲线和其他动画相同：Motion.StandardEase
        var animation = new DoubleAnimationUsingKeyFrames
        {
            FillBehavior = FillBehavior.Stop,
            EnableDependentAnimation = dependent,
        };
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = TimeSpan.Zero, Value = from });
        animation.KeyFrames.Add(new SplineDoubleKeyFrame
        {
            KeyTime = duration,
            Value = to,
            KeySpline = new KeySpline
            {
                ControlPoint1 = new Windows.Foundation.Point(Motion.StandardEase1.X, Motion.StandardEase1.Y),
                ControlPoint2 = new Windows.Foundation.Point(Motion.StandardEase2.X, Motion.StandardEase2.Y),
            },
        });
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        storyboard.Children.Add(animation);
    }

    // 左右方向键切换
    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var step = e.Key switch
        {
            VirtualKey.Left => -1,
            VirtualKey.Right => 1,
            _ => 0,
        };
        if (step == 0 || _segments.Count == 0)
        {
            return;
        }

        var next = Math.Clamp(SelectedIndex + step, 0, _segments.Count - 1);
        _segments[next].IsChecked = true;
        _segments[next].Focus(FocusState.Keyboard);
        e.Handled = true;
    }
}
