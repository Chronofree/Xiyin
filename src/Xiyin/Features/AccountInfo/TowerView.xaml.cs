using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Themes;

namespace Xiyin.Features.AccountInfo;

// 账号信息页的“深塔”
public sealed partial class TowerView : UserControl
{
    private int _kind;

    public TowerView() => InitializeComponent();

    public TowerViewModel ViewModel { get; } = App.Services.GetRequiredService<AccountInfoViewModel>().Tower;

    // 切换种类时，内容从切换方向滑入
    private void TowerKindBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var kind = sender.SelectedItem == MatrixItem ? 1 : sender.SelectedItem == SlashItem ? 2 : 0;
        var direction = kind - _kind;
        _kind = kind;
        _ = SwitchKindAsync(kind, direction);
    }

    // 等新内容换好再滑入，不然动画会先带着旧内容
    private async Task SwitchKindAsync(int kind, int direction)
    {
        if (await ViewModel.SetKindAsync(kind))
        {
            MotionHelper.PlaySlideIn(TowerContent, direction);
        }
    }

    private void PeriodBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => ViewModel.SelectPeriod(PeriodBox.SelectedIndex);
}
