using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Xiyin.Themes;

namespace Xiyin.Features.Gacha;

// 抽卡页的“五星”
public sealed partial class GachaFiveStarView : UserControl
{
    public GachaFiveStarView() => InitializeComponent();

    public GachaViewModel ViewModel { get; } = App.Services.GetRequiredService<GachaViewModel>();

    private void Item_PointerEntered(object sender, PointerRoutedEventArgs e) => SetHover(sender, 1);

    private void Item_PointerExited(object sender, PointerRoutedEventArgs e) => SetHover(sender, 0);

    private static void SetHover(object sender, double opacity)
    {
        var layer = ((Grid)sender).Children[0];
        if (!MotionHelper.AnimationsEnabled)
        {
            layer.OpacityTransition = null;
        }

        layer.Opacity = opacity;
    }
}
