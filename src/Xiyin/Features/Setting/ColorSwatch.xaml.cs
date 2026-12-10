using System.Windows.Input;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Xiyin.Core.Theming;

namespace Xiyin.Features.Setting;

public sealed partial class ColorSwatch : UserControl
{
    public static readonly DependencyProperty HexProperty = DependencyProperty.Register(
        nameof(Hex), typeof(string), typeof(ColorSwatch), new PropertyMetadata("", OnChanged));

    public static readonly DependencyProperty CurrentProperty = DependencyProperty.Register(
        nameof(Current), typeof(string), typeof(ColorSwatch), new PropertyMetadata("", OnChanged));

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(ColorSwatch), new PropertyMetadata("", OnChanged));

    public static readonly DependencyProperty GradientProperty = DependencyProperty.Register(
        nameof(Gradient), typeof(bool), typeof(ColorSwatch), new PropertyMetadata(false, OnChanged));

    public static readonly DependencyProperty CommandProperty = DependencyProperty.Register(
        nameof(Command), typeof(ICommand), typeof(ColorSwatch), new PropertyMetadata(null));

    public ColorSwatch()
    {
        InitializeComponent();
        Update();
    }

    /// <summary>这个色块的颜色，如 #2BA6B5</summary>
    public string Hex
    {
        get => (string)GetValue(HexProperty);
        set => SetValue(HexProperty, value);
    }

    /// <summary>当前选中的颜色；和 Hex 相同时显示为选中</summary>
    public string Current
    {
        get => (string)GetValue(CurrentProperty);
        set => SetValue(CurrentProperty, value);
    }

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>主题色色块：和主题色按钮一样画成渐变</summary>
    public bool Gradient
    {
        get => (bool)GetValue(GradientProperty);
        set => SetValue(GradientProperty, value);
    }

    /// <summary>点击时以 Hex 为参数执行</summary>
    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((ColorSwatch)d).Update();

    private void Update()
    {
        var color = RgbColor.TryParse(Hex);
        Fill.Fill = color is { } c
            ? Gradient ? GradientOf(c) : new SolidColorBrush(ToColor(c))
            : new SolidColorBrush(Colors.Transparent);

        if (color is { } fill)
        {
            var on = ColorMath.ChooseTextOn(fill);
            Check.Foreground = new SolidColorBrush(ColorHelper.FromArgb(0xFF, on.R, on.G, on.B));
        }

        var selected = Hex.Length > 0 && string.Equals(Hex, Current, StringComparison.OrdinalIgnoreCase);
        Ring.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        Check.Visibility = Ring.Visibility;

        ToolTipService.SetToolTip(Root, string.IsNullOrEmpty(Label) ? null : Label);
        AutomationProperties.SetName(Root, Label);
    }

    private static LinearGradientBrush GradientOf(RgbColor color)
    {
        var gradient = AccentGradient.For(color);
        var brush = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(1, 1) };
        brush.GradientStops.Add(new GradientStop { Color = ToColor(gradient.Start), Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = ToColor(gradient.End), Offset = 1 });
        return brush;
    }

    private static Windows.UI.Color ToColor(RgbColor c) => ColorHelper.FromArgb(0xFF, c.R, c.G, c.B);

    private void Root_Click(object sender, RoutedEventArgs e)
    {
        if (Command is { } command && command.CanExecute(Hex))
        {
            command.Execute(Hex);
        }
    }
}
