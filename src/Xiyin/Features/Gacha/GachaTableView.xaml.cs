using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Xiyin.Features.Gacha;

// 抽卡页的“记录表”
public sealed partial class GachaTableView : UserControl
{
    public GachaTableView() => InitializeComponent();

    public GachaViewModel ViewModel { get; } = App.Services.GetRequiredService<GachaViewModel>();

    private void PoolFilterBox_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.SetPoolFilter(PoolFilterBox.SelectedIndex);

    private void RankToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { Tag: string tag } toggle && int.TryParse(tag, out var rank))
        {
            ViewModel.SetRankFilter(rank, toggle.IsChecked == true);
        }
    }
}
