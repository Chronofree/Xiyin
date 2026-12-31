using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Controls;
using Xiyin.Core.Gacha;
using Xiyin.Themes;

namespace Xiyin.Features.Gacha;

public sealed partial class GachaPage : Page
{
    public GachaViewModel ViewModel { get; } = App.Services.GetRequiredService<GachaViewModel>();

    public GachaPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.NoticeRaised += (_, notice) => Toast.Show(notice);

        MotionHelper.AddPressFeedback(UpdateButton);
    }

    public double Dim(bool enabled) => Dimming.Unless(enabled);

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.Activate();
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
            MotionHelper.PlayCardEnter(PaneOf(ViewModel.View), TimeSpan.Zero);
        }
    }

    private void ViewBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (sender.SelectedItem is not { } item)
        {
            return;
        }

        var view = (GachaView)sender.Items.IndexOf(item);
        var previous = ViewModel.View;
        if (view == previous)
        {
            return;
        }

        ViewModel.SetView(view);
        MotionHelper.PlaySlideIn(PaneOf(view), view > previous ? 1 : -1);
    }

    private UIElement PaneOf(GachaView view) => view switch
    {
        GachaView.Table => TablePane,
        GachaView.FiveStars => FiveStarPane,
        _ => OverviewPane,
    };

    private void PlayerBox_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.SelectPlayer(PlayerBox.SelectedIndex);

    private void Retry_Click(object sender, RoutedEventArgs e) => _ = ViewModel.ReloadAsync();

    private void PasteLink_Click(object sender, RoutedEventArgs e) => _ = ShowPasteLinkDialogAsync();

    private void CopyLink_Click(object sender, RoutedEventArgs e) => _ = CopyLinkAsync();

    private void EnableLogging_Click(object sender, RoutedEventArgs e) => _ = ShowEnableLoggingDialogAsync();

    private void Import_Click(object sender, RoutedEventArgs e) => _ = PickAndImportAsync();

    private void Export_Click(object sender, RoutedEventArgs e) => _ = ViewModel.ExportAsync();

    private void Complete_Click(object sender, RoutedEventArgs e) => _ = ShowCompletionGuideAsync();

    private void DeleteCompleted_Click(object sender, RoutedEventArgs e) => _ = ShowDeleteCompletedDialogAsync();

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

    // 先确认链接有效，再说明风险；不是当前账号的链接每次都要确认
    private async Task CopyLinkAsync()
    {
        if (await ViewModel.FindLinkToCopyAsync() is not { } link || !IsLoaded)
        {
            return;
        }

        var mismatch = ViewModel.DescribeMismatch(link);
        if ((mismatch is not null || !ViewModel.SkipCopyLinkWarning) && !await ConfirmCopyLinkAsync(mismatch))
        {
            return;
        }

        ViewModel.CopyLink(link);
    }

    // mismatch：链接不是当前账号时的说明
    private async Task<bool> ConfirmCopyLinkAsync(string? mismatch)
    {
        var panel = new StackPanel { Spacing = 12 };
        if (mismatch is not null)
        {
            panel.Children.Add(new InfoBar
            {
                Severity = InfoBarSeverity.Warning,
                Message = mismatch,
                IsClosable = false,
                IsOpen = true,
            });
        }

        panel.Children.Add(new TextBlock
        {
            Text = GachaMessages.CopyLinkWarning(otherAccount: mismatch is not null),
            TextWrapping = TextWrapping.Wrap,
        });

        var skip = new CheckBox { Content = "不再提示" };
        if (mismatch is null)
        {
            panel.Children.Add(skip);
        }

        // 账号不一致时，按 Enter 是取消
        var dialog = mismatch is null
            ? Dialogs.Create("复制抽卡链接", panel, "复制")
            : Dialogs.Create("复制抽卡链接", panel, "仍要复制", defaultButton: ContentDialogButton.Close);
        if (await Dialogs.ShowAsync(dialog, this, "抽卡") != ContentDialogResult.Primary)
        {
            return false;
        }

        if (skip.IsChecked == true)
        {
            ViewModel.SkipCopyLinkWarning = true;
        }

        return true;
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

    private async Task PickAndImportAsync() => await ImportAsync(await ViewModel.PickImportFileAsync());

    // “导入…”和“补全记录…”都走这里：按文件内容判断走哪个流程，选错入口也没关系；两种都不是时不导入
    private async Task ImportAsync(string? path)
    {
        if (path is null)
        {
            return;
        }

        switch (await ViewModel.CheckFileAsync(path))
        {
            case GachaFileKind.Data:
                await ViewModel.ImportDataAsync(path);
                break;
            case GachaFileKind.Completion:
                await ImportCompletionAsync(path);
                break;
        }
    }

    // 第一步是保存模板，用主题色突出
    private async Task ShowCompletionGuideAsync()
    {
        var dialog = Dialogs.Create("补全抽卡记录", new CompletionGuideView(), "保存模板…");
        dialog.SecondaryButtonText = "选择表格…";

        var result = await Dialogs.ShowAsync(dialog, this, "抽卡");
        if (result == ContentDialogResult.Primary)
        {
            await ViewModel.SaveTemplateAsync();
        }
        else if (result == ContentDialogResult.Secondary)
        {
            await ImportAsync(await ViewModel.PickTableFileAsync());
        }
    }

    // 填错时列出全部问题，改好后可以直接重新选择
    private async Task ImportCompletionAsync(string path)
    {
        if (await ViewModel.PrepareCompletionAsync(path) is not { } plan || !IsLoaded)
        {
            return;
        }

        if (plan.Kind != GachaCompletionKind.Invalid)
        {
            if (await ConfirmCompletionAsync(plan))
            {
                await ViewModel.ApplyCompletionAsync(plan);
            }

            return;
        }

        var problems = new CompletionProblemsView { Lines = plan.Problems.Select(p => GachaMessages.Describe(p)).ToList() };
        var dialog = Dialogs.Create($"表格里有 {plan.Problems.Count} 处需要修改", problems, "重新选择…", close: "关闭");
        if (await Dialogs.ShowAsync(dialog, this, "抽卡") == ContentDialogResult.Primary)
        {
            await ImportAsync(await ViewModel.PickTableFileAsync());
        }
    }

    private async Task<bool> ConfirmCompletionAsync(GachaCompletionPlan plan)
    {
        var view = new CompletionPlanView
        {
            AccountText = ViewModel.CurrentPlayerLabel,
            ManualText = $"新增 {GachaText.Count(plan.Manual)} 条",
            SimulatedText = $"自动补齐 {GachaText.Count(plan.Simulated)} 条",
            SkippedText = $"跳过 {GachaText.Count(plan.Skipped)} 条",
            ChangeLines = plan.Changes.Select(ViewModel.DescribeChange).ToList(),
            WarningLines = plan.Warnings.Select(w => GachaMessages.Describe(w)).ToList(),
        };
        return await Dialogs.ShowAsync(Dialogs.Create("导入补全的记录？", view, "导入"), this, "抽卡") == ContentDialogResult.Primary;
    }

    private async Task ShowDeleteCompletedDialogAsync()
    {
        var text = $"将删除 {ViewModel.CurrentPlayerLabel} 的 {GachaText.Count(ViewModel.CompletedRecordCount)} 条补全的记录（手动和模拟），"
                   + "恢复到补全前的状态，官方记录不受影响。\n\n以后还想恢复时，请先导出。";
        var dialog = Dialogs.Create("删除补全的记录", new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, "删除");
        dialog.SecondaryButtonText = "先导出…";
        dialog.DefaultButton = ContentDialogButton.Close;

        var result = await Dialogs.ShowAsync(dialog, this, "抽卡");
        if (result == ContentDialogResult.Primary)
        {
            await ViewModel.DeleteCompletedAsync();
        }
        else if (result == ContentDialogResult.Secondary)
        {
            await ViewModel.ExportAsync();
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