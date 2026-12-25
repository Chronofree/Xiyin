using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Controls;
using Xiyin.Core.Community;
using Xiyin.Themes;

namespace Xiyin.Features.AccountInfo;

public sealed partial class AccountInfoPage : Page
{
    private int _viewIndex;

    public AccountInfoViewModel ViewModel { get; } = App.Services.GetRequiredService<AccountInfoViewModel>();

    public AccountInfoPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.NoticeRaised += (_, notice) => Toast.Show(notice);

        MotionHelper.AddPressFeedback(RefreshButton);
        MotionHelper.AddPressFeedback(SignButton);
        MotionHelper.AddPressFeedback(TowerRefreshButton);
        MotionHelper.AddPressFeedback(BriefingRefreshButton);
    }

    public double Dim(bool enabled) => Dimming.Unless(enabled);

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        LoginWindow.AccountSaved += OnAccountSaved;
        ViewModel.Activate();
        PlayEnter();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        LoginWindow.AccountSaved -= OnAccountSaved;
        ViewModel.Deactivate();
    }

    private void OnAccountSaved(LoginOutcome outcome) => ViewModel.OnAccountSaved(outcome);

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AccountInfoViewModel.ContentStateName))
        {
            VisualStateManager.GoToState(this, "Content" + ViewModel.ContentStateName, false);
            if (ViewModel.ContentStateName == "Ready")
            {
                PlayEnter();
            }
        }
    }

    // ===== 动效 =====

    // 当前视图进场
    private void PlayEnter()
    {
        if (ContentPanel.Visibility != Visibility.Visible)
        {
            return;
        }

        if (ViewModel.IsOverview)
        {
            OverviewPane.PlayEnter();
            return;
        }

        MotionHelper.PlayCardEnter(CurrentView(), TimeSpan.Zero);
    }

    private UIElement CurrentView() => _viewIndex switch
    {
        1 => SignPane,
        2 => TowerPane,
        3 => BriefingPane,
        _ => OverviewPane,
    };

    // 切换视图时，内容从切换方向滑入
    private void ViewBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var index = sender.SelectedItem == SignItem ? 1
            : sender.SelectedItem == TowerItem ? 2
            : sender.SelectedItem == BriefingItem ? 3
            : 0;
        var direction = index - _viewIndex;
        _viewIndex = index;
        ViewModel.SetView(index);
        MotionHelper.PlaySlideIn(CurrentView(), direction);
    }

    private void AccountBox_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.SelectAccount(AccountBox.SelectedIndex);

    private void Login_Click(object sender, RoutedEventArgs e) => LoginWindow.Open(ActualTheme, XamlRoot);

    private void Retry_Click(object sender, RoutedEventArgs e) => _ = ViewModel.ReloadAsync(autoRefresh: true);

    private void AutoSignItem_Click(object sender, RoutedEventArgs e) => _ = ViewModel.SetAutoSignAsync(!ViewModel.AutoSignChecked);

    private void Manage_Click(object sender, RoutedEventArgs e) => _ = ShowManageDialogAsync();

    private void SignOut_Click(object sender, RoutedEventArgs e) => _ = ShowSignOutDialogAsync();

    // ===== 对话框 =====

    private async Task ShowManageDialogAsync()
    {
        var choices = new RadioButtons { Header = "主账号" };
        foreach (var label in ViewModel.ManageLabels)
        {
            choices.Items.Add(label);
        }

        choices.SelectedIndex = ViewModel.MainIndex;

        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock
        {
            Text = "主页信息卡显示主账号的体力。",
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(choices);

        if (await Dialogs.ShowAsync(Dialogs.Create("管理账号", panel, "保存"), this, "账号信息") == ContentDialogResult.Primary)
        {
            await ViewModel.SetMainAsync(choices.SelectedIndex);
        }
    }

    private async Task ShowSignOutDialogAsync()
    {
        var count = ViewModel.CurrentUserRoleCount;
        var text = $"将删除 {ViewModel.CurrentAccountLabel} 的登录信息，之后不再为它自动签到。";
        if (count > 1)
        {
            text += $"同一社区账号下的 {count} 个角色会一起退出。";
        }

        var deleteRecords = new CheckBox { Content = "同时删除本机的签到、深塔和简报记录" };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(deleteRecords);

        var dialog = Dialogs.Create("退出此账号", panel, "退出账号");
        dialog.DefaultButton = ContentDialogButton.Close;

        if (await Dialogs.ShowAsync(dialog, this, "账号信息") == ContentDialogResult.Primary)
        {
            await ViewModel.SignOutAsync(deleteRecords.IsChecked == true);
        }
    }
}
