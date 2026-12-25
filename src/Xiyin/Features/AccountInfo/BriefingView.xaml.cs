using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Controls;

namespace Xiyin.Features.AccountInfo;

// 账号信息页的“简报”
public sealed partial class BriefingView : UserControl
{
    public BriefingView()
    {
        InitializeComponent();

        // 换种类或期数：卡片不动，分布条变到新长度（总数由 RollingText 自己滚动）
        ViewModel.RecordShown += (_, _) => DataBar.PlayAll(BriefingContent);
    }

    public BriefingViewModel ViewModel { get; } = App.Services.GetRequiredService<AccountInfoViewModel>().Briefing;

    private void BriefingKindBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) =>
        ViewModel.KindIndex = sender.SelectedItem == MonthItem ? 1 : sender.SelectedItem == VersionItem ? 2 : 0;

    private void BriefingPeriodBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => ViewModel.SelectPeriod(BriefingPeriodBox.SelectedIndex);
}
