using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Xiyin.Core.Common;
using Xiyin.Themes;

namespace Xiyin.Controls;

// 数字变化时从旧值滚动到新值；不是数字时直接换
public sealed partial class RollingText : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(RollingText), new PropertyMetadata("", (d, _) => ((RollingText)d).OnTextChanged()));

    public static readonly DependencyProperty TextStyleProperty = DependencyProperty.Register(
        nameof(TextStyle), typeof(Style), typeof(RollingText), new PropertyMetadata(null));

    private readonly Stopwatch _clock = new();
    private RollingNumber? _number;

    public RollingText()
    {
        InitializeComponent();
        Unloaded += (_, _) => Finish();
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public Style? TextStyle
    {
        get => (Style?)GetValue(TextStyleProperty);
        set => SetValue(TextStyleProperty, value);
    }

    // 还在滚动时又变了，从当前显示的数继续
    private void OnTextChanged()
    {
        var number = IsLoaded && MotionHelper.AnimationsEnabled ? RollingNumber.Between(Label.Text, Text) : null;
        if (number is null)
        {
            Finish();
            return;
        }

        if (_number is null)
        {
            CompositionTarget.Rendering += OnRendering;
        }

        _number = number;
        _clock.Restart();
    }

    private void OnRendering(object? sender, object e)
    {
        var progress = _clock.Elapsed / Motion.NumberRoll;
        if (_number is null || progress >= 1)
        {
            Finish();
            return;
        }

        Label.Text = _number.At(progress);
    }

    private void Finish()
    {
        if (_number is not null)
        {
            _number = null;
            CompositionTarget.Rendering -= OnRendering;
        }

        Label.Text = Text;
    }
}
