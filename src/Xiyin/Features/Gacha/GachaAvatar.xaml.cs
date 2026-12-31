using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Xiyin.Features.Gacha;

// 五星的头像或武器图标，总览和五星页共用；没有图标时显示名称首字
public sealed partial class GachaAvatar : UserControl
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
        nameof(Item), typeof(GachaIconItem), typeof(GachaAvatar), new PropertyMetadata(null));

    // 头像图里，整图和圆的直径之比
    private const double PictureScale = 256.0 / 201;

    public GachaAvatar() => InitializeComponent();

    public GachaIconItem? Item
    {
        get => (GachaIconItem?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    // 直径或边长，只在创建时读取
    public double Size { get; set; } = 28;

    // 底色用圆角方形，否则是圆形
    public bool IsSquare { get; set; }

    public CornerRadius Corner(double size, bool square) => new(square ? 9 : size / 2);

    public double InitialSize(double size) => Math.Round(size * 0.45);

    public double PictureSize(double size) => size * PictureScale;

    public double PictureOffset(double size) => (size - PictureSize(size)) / 2;
}
