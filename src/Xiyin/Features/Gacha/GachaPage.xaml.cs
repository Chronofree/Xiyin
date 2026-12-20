using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Xiyin.Themes;

namespace Xiyin.Features.Gacha;

public sealed partial class GachaPage : Page
{

    private int _shownPoolIndex = -1;

    public GachaViewModel ViewModel { get; } = App.Services.GetRequiredService<GachaViewModel>();

    public GachaPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.NoticeRaised += (_, notice) => Toast.Show(notice);

        AddPressFeedback(UpdateButton);
    }

    public double Dim(bool enabled) => Dimming.Unless(enabled);

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.Activate();
        VisualStateManager.GoToState(this, ViewModel.BannerKindName, false);
        PlayEnter();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => ViewModel.Deactivate();

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GachaViewModel.ContentStateName))
        {
            VisualStateManager.GoToState(this, "Content" + ViewModel.ContentStateName, false);
            if (ViewModel.ContentStateName == "Ready")
            {
                PlayEnter();
            }
        }
        else if (e.PropertyName == nameof(GachaViewModel.BannerKindName))
        {
            VisualStateManager.GoToState(this, ViewModel.BannerKindName, false);
        }
        else if (e.PropertyName == nameof(GachaViewModel.DetailTitle))
        {
            OnPoolChanged();
        }
    }

    // ===== 动效 =====

    // 总览先保底条带后详情卡；记录表整张卡片进场
    private void PlayEnter()
    {
        _shownPoolIndex = SelectedPoolIndex();
        if (ContentPanel.Visibility != Visibility.Visible)
        {
            return;
        }

        if (ViewModel.IsOverview)
        {
            MotionHelper.PlayCardEnter(PoolStrip, TimeSpan.Zero);
            MotionHelper.PlayCardEnter(DetailCard, Motion.CardStagger);
        }
        else
        {
            MotionHelper.PlayCardEnter(TableView, TimeSpan.Zero);
        }
    }

    // 点另一个卡池时，详情卡从那个卡池所在的方向滑入
    private void OnPoolChanged()
    {
        var index = SelectedPoolIndex();
        if (_shownPoolIndex >= 0 && index >= 0 && index != _shownPoolIndex)
        {
            MotionHelper.PlaySlideIn(DetailCard, index - _shownPoolIndex);
        }

        _shownPoolIndex = index;
    }

    private int SelectedPoolIndex() => ViewModel.Pools.ToList().FindIndex(p => p.IsSelected);

    private void ViewBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var table = sender.SelectedItem == TableItem;
        if (table == ViewModel.IsRecordTable)
        {
            return;
        }

        ViewModel.SetView(table);
        MotionHelper.PlaySlideIn(table ? TableView : OverviewView, table ? 1 : -1);
    }

    private void PoolFilterBox_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.SetPoolFilter(PoolFilterBox.SelectedIndex);

    private void RankToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { Tag: string tag } toggle && int.TryParse(tag, out var rank))
        {
            ViewModel.SetRankFilter(rank, toggle.IsChecked == true);
        }
    }

    private void PlayerBox_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.SelectPlayer(PlayerBox.SelectedIndex);

    private void BeginnerItem_Click(object sender, RoutedEventArgs e) =>
        ViewModel.SetShowBeginnerPools(!ViewModel.ShowBeginnerPools);

    // 切换卡池时开关跟着变也会触发这里，值相同就不处理
    private void SkipFirstSwitch_Toggled(object sender, RoutedEventArgs e) =>
        ViewModel.SetSkipFirstFiveStar(SkipFirstSwitch.IsOn);

    private void Retry_Click(object sender, RoutedEventArgs e) => _ = ViewModel.ReloadAsync();

    private void PasteLink_Click(object sender, RoutedEventArgs e) => _ = ShowPasteLinkDialogAsync();

    private void EnableLogging_Click(object sender, RoutedEventArgs e) => _ = ShowEnableLoggingDialogAsync();

    private void Import_Click(object sender, RoutedEventArgs e) => _ = ViewModel.ImportAsync();

    private void Export_Click(object sender, RoutedEventArgs e) => _ = ViewModel.ExportAsync();

    private void DeletePlayer_Click(object sender, RoutedEventArgs e) => _ = ShowDeletePlayerDialogAsync();

    // ===== 对话框 =====

    private async Task ShowPasteLinkDialogAsync()
    {
        var box = new TextBox
        {
            Height = 96,
            TextWrapping = TextWrapping.Wrap,
            PlaceholderText = "https://aki-gm-resources.aki-game.com/aki/gacha/index.html#/record?…",
        };
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock
        {
            Text = "粘贴唤取记录的链接。链接里有你的玩家 ID，只在本机使用。",
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(box);

        if (await CreateDialog("粘贴链接", panel, "获取").ShowAsync() == ContentDialogResult.Primary)
        {
            ViewModel.UpdateWithLinkText(box.Text);
        }
    }

    private async Task ShowEnableLoggingDialogAsync()
    {
        var running = ViewModel.IsGameRunning;
        var text = "汐音会修改游戏的 Engine.ini，只删掉关闭日志的那一行；修改前先在同一文件夹备份原文件。";
        if (running)
        {
            text += "\n\n游戏正在运行，请先退出游戏。";
        }

        var dialog = CreateDialog("开启游戏日志", new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, "开启日志");
        dialog.IsPrimaryButtonEnabled = !running;

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            ViewModel.EnableLogging();
        }
    }

    private async Task ShowDeletePlayerDialogAsync()
    {
        var text = $"将删除 {ViewModel.CurrentPlayerLabel} 的全部 {ViewModel.CurrentRecordCount:N0} 条抽卡记录，不能撤销。"
                   + "游戏时长等其他数据不受影响。";
        var dialog = CreateDialog("删除此账号的记录", new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, "删除");
        dialog.SecondaryButtonText = "先导出…";
        dialog.DefaultButton = ContentDialogButton.Close;

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            await ViewModel.DeleteCurrentPlayerAsync();
        }
        else if (result == ContentDialogResult.Secondary)
        {
            await ViewModel.ExportAsync();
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