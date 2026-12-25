using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Core.Community;
using Xiyin.Themes;

namespace Xiyin.Features.AccountInfo;

// 账号信息页的“概览”
public sealed partial class OverviewView : UserControl
{
    public OverviewView() => InitializeComponent();

    public AccountInfoViewModel ViewModel { get; } = App.Services.GetRequiredService<AccountInfoViewModel>();

    public Visibility Any(IReadOnlyList<OverviewTile> tiles) => tiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility Not(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    // 先大数字后卡片
    public void PlayEnter()
    {
        MotionHelper.PlayCardEnter(OverviewHero, TimeSpan.Zero);
        MotionHelper.PlayCardEnter(OverviewCard, Motion.CardStagger);
    }
}
