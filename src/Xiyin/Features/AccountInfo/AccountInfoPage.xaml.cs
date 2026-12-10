using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Xiyin.Core.Community;
using Xiyin.Themes;

namespace Xiyin.Features.AccountInfo;

public sealed partial class AccountInfoPage : Page
{

    private int _viewIndex;
    private int _towerKind;
    private int _briefingKind;

    public AccountInfoViewModel ViewModel { get; } = App.Services.GetRequiredService<AccountInfoViewModel>();

    public AccountInfoPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.NoticeRaised += (_, notice) => Toast.Show(notice);

        AddPressFeedback(RefreshButton);
        AddPressFeedback(SignButton);
        AddPressFeedback(TowerRefreshButton);
        AddPressFeedback(BriefingRefreshButton);
    }

    public double Dim(bool enabled) => Dimming.Unless(enabled);

    public Visibility Any(IReadOnlyList<OverviewTile> tiles) => tiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility Not(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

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

    // 当前视图的内容依次进场；概览先大数字后卡片
    private void PlayEnter()
    {
        if (ContentPanel.Visibility != Visibility.Visible)
        {
            return;
        }

        if (ViewModel.IsOverview)
        {
            MotionHelper.PlayCardEnter(OverviewHero, TimeSpan.Zero);
            MotionHelper.PlayCardEnter(OverviewCard, Motion.CardStagger);
            return;
        }

        MotionHelper.PlayCardEnter(CurrentView(), TimeSpan.Zero);
    }

    private UIElement CurrentView() => _viewIndex switch
    {
        1 => SignView,
        2 => TowerView,
        3 => BriefingView,
        _ => OverviewView,
    };

    // 切换视图、种类时，内容从切换方向滑入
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

    private void TowerKindBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var kind = sender.SelectedItem == MatrixItem ? 1 : sender.SelectedItem == SlashItem ? 2 : 0;
        var direction = kind - _towerKind;
        _towerKind = kind;
        ViewModel.Tower.KindIndex = kind;
        MotionHelper.PlaySlideIn(TowerContent, direction);
    }

    private void PeriodBox_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.Tower.SelectPeriod(PeriodBox.SelectedIndex);

    private void BriefingKindBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var kind = sender.SelectedItem == MonthItem ? 1 : sender.SelectedItem == VersionItem ? 2 : 0;
        var direction = kind - _briefingKind;
        _briefingKind = kind;
        ViewModel.Briefing.KindIndex = kind;
        MotionHelper.PlaySlideIn(BriefingContent, direction);
    }

    private void BriefingPeriodBox_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.Briefing.SelectPeriod(BriefingPeriodBox.SelectedIndex);

    private void AccountBox_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.SelectAccount(AccountBox.SelectedIndex);

    private void Login_Click(object sender, RoutedEventArgs e) => LoginWindow.Open(ActualTheme);

    private void Retry_Click(object sender, RoutedEventArgs e) => _ = ViewModel.ReloadAsync(autoRefresh: true);

    private void SignRetry_Click(object sender, RoutedEventArgs e) => ViewModel.RetrySign();

    private void PreviousMonth_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.Sign.PreviousMonth();
        MotionHelper.PlaySlideIn(MonthItemsPanel, -1);
    }

    private void NextMonth_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.Sign.NextMonth();
        MotionHelper.PlaySlideIn(MonthItemsPanel, 1);
    }

    private void ThisMonth_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.Sign.ThisMonth();
        MotionHelper.PlaySlideIn(MonthItemsPanel, 1);
    }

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

        if (await CreateDialog("管理账号", panel, "保存").ShowAsync() == ContentDialogResult.Primary)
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

        var dialog = CreateDialog("退出此账号", panel, "退出账号");
        dialog.DefaultButton = ContentDialogButton.Close;

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.SignOutAsync(deleteRecords.IsChecked == true);
        }
    }

    private ContentDialog CreateDialog(string title, object content, string primaryText) => new()
    {
        XamlRoot = XamlRoot,
        RequestedTheme = ActualTheme,
        Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
        Title = title,
        Content = content,
        PrimaryButtonText = primaryText,
        CloseButtonText = "取消",
        DefaultButton = ContentDialogButton.Primary,
    };

    private static void AddPressFeedback(Button button)
    {
        button.AddHandler(PointerPressedEvent,
            new PointerEventHandler((_, _) => MotionHelper.AnimateScale(button, Motion.ButtonPressScale, Motion.Press)),
            handledEventsToo: true);
        button.AddHandler(PointerReleasedEvent,
            new PointerEventHandler((_, _) => MotionHelper.AnimateScale(button, 1f, Motion.Press)),
            handledEventsToo: true);
        button.PointerExited += (_, _) => MotionHelper.AnimateScale(button, 1f, Motion.Press);
        button.PointerCaptureLost += (_, _) => MotionHelper.AnimateScale(button, 1f, Motion.Press);
    }
}
