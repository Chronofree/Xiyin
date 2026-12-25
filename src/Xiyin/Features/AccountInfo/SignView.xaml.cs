using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Themes;

namespace Xiyin.Features.AccountInfo;

// 账号信息页的“签到”
public sealed partial class SignView : UserControl
{
    private readonly AccountInfoViewModel _account = App.Services.GetRequiredService<AccountInfoViewModel>();

    public SignView() => InitializeComponent();

    public SignViewModel ViewModel => _account.Sign;

    public double Dim(bool enabled) => Dimming.Unless(enabled);

    private void SignRetry_Click(object sender, RoutedEventArgs e) => _account.RetrySign();

    private void PreviousMonth_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.PreviousMonth();
        MotionHelper.PlaySlideIn(MonthItemsPanel, -1);
    }

    private void NextMonth_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.NextMonth();
        MotionHelper.PlaySlideIn(MonthItemsPanel, 1);
    }

    private void ThisMonth_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.ThisMonth();
        MotionHelper.PlaySlideIn(MonthItemsPanel, 1);
    }
}
