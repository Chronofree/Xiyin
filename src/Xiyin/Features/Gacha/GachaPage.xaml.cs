using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Controls;
using Xiyin.Core.Game;
using Xiyin.Themes;

namespace Xiyin.Features.Gacha;

public sealed partial class GachaPage : Page
{
    // 提示条上边的位置，滚动超过这里就看不全了
    private const double BannerTop = 56;

    public GachaViewModel ViewModel { get; } = App.Services.GetRequiredService<GachaViewModel>();

    public GachaPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.NoticeRaised += (_, notice) => Toast.Show(notice);
        ViewModel.BannerRaised += (_, notice) => ShowToastWhenScrolled(notice);

        MotionHelper.AddPressFeedback(UpdateButton);
    }

    public double Dim(bool enabled) => Dimming.Unless(enabled);

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.Activate();
        PlayEnter();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => ViewModel.Deactivate();

    // 已经往下翻、看不到提示条时，再用小提示说一声
    private void ShowToastWhenScrolled(Notice notice)
    {
        if (PageScroller.VerticalOffset > BannerTop)
        {
            Toast.Show(notice);
        }
    }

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
        }
        else
        {
            MotionHelper.PlayCardEnter(TablePane, TimeSpan.Zero);
        }
    }

    private void ViewBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var table = sender.SelectedItem == TableItem;
        if (table == ViewModel.IsRecordTable)
        {
            return;
        }

        ViewModel.SetView(table);
        MotionHelper.PlaySlideIn(table ? TablePane : OverviewPane, table ? 1 : -1);
    }

    private void PlayerBox_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.SelectPlayer(PlayerBox.SelectedIndex);

    private void BeginnerItem_Click(object sender, RoutedEventArgs e) =>
        ViewModel.SetShowBeginnerPools(!ViewModel.ShowBeginnerPools);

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
            Text = "请粘贴唤取记录链接。链接中包含玩家 ID，仅在本机使用。",
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(box);

        if (await Dialogs.ShowAsync(Dialogs.Create("粘贴链接", panel, "获取"), this, "抽卡") == ContentDialogResult.Primary)
        {
            ViewModel.UpdateWithLinkText(box.Text);
        }
    }

    private async Task ShowEnableLoggingDialogAsync()
    {
        var running = ViewModel.IsGameRunning;
        var text = "汐音将修改游戏的 Engine.ini，仅删除关闭日志的一行；修改前会在同一文件夹中备份原文件。";
        if (running)
        {
            text += "\n\n游戏正在运行，请先退出游戏。";
        }

        var dialog = Dialogs.Create("开启游戏日志", new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, "开启日志");
        dialog.IsPrimaryButtonEnabled = !running;

        if (await Dialogs.ShowAsync(dialog, this, "抽卡") == ContentDialogResult.Primary)
        {
            ViewModel.EnableLogging();
        }
    }

    private async Task ShowDeletePlayerDialogAsync()
    {
        var text = $"将删除 {ViewModel.CurrentPlayerLabel} 的全部 {ViewModel.CurrentRecordCount:N0} 条抽卡记录，不能撤销。"
                   + "游戏时长等其他数据不受影响。";
        var dialog = Dialogs.Create("删除此账号的记录", new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, "删除");
        dialog.SecondaryButtonText = "先导出…";
        dialog.DefaultButton = ContentDialogButton.Close;

        var result = await Dialogs.ShowAsync(dialog, this, "抽卡");
        if (result == ContentDialogResult.Primary)
        {
            await ViewModel.DeleteCurrentPlayerAsync();
        }
        else if (result == ContentDialogResult.Secondary)
        {
            await ViewModel.ExportAsync();
        }
    }
}