namespace Xiyin.Themes;

// 暂时不能用的按钮、翻页等统一变暗到同一个透明度；XAML 里用 XiyinDimOpacity
public static class Dimming
{
    public const double Opacity = 0.5;

    public static double When(bool dimmed) => dimmed ? Opacity : 1;

    public static double Unless(bool enabled) => enabled ? 1 : Opacity;
}
