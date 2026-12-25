using System.ComponentModel;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Controls;
using Xiyin.Core.Resource;
using Xiyin.Themes;

namespace Xiyin.Features.Resource;

public sealed partial class ResourcePage : Page
{
    public ResourceViewModel ViewModel { get; } = App.Services.GetRequiredService<ResourceViewModel>();

    public ResourcePage()
    {
        InitializeComponent();
        ViewModel.ChooseMode = (operation, check, free) => GameDialogs.ChooseModeAsync(XamlRoot, ActualTheme, operation, check, free);

        Loaded += (_, _) =>
        {
            ViewModel.Activate();
            ViewModel.PropertyChanged += OnViewModelPropertyChanged;
            ShowStatus();
            MotionHelper.PlayCardEnter(StatusPanel, TimeSpan.Zero);
            if (ViewModel.HasTask)
            {
                MotionHelper.PlayCardEnter(TaskCard, Motion.CardStagger);
            }
        };
        Unloaded += (_, _) =>
        {
            ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            ViewModel.Deactivate();
        };
    }

    // 状态说明的文字和图标颜色
    private void ShowStatus()
    {
        StatusText.Text = ViewModel.StatusSummary;
        VisualStateManager.GoToState(
            this,
            ViewModel.StatusIcon switch
            {
                ResourceStatusIcon.Info or ResourceStatusIcon.Checking => "StatusMuted",
                ResourceStatusIcon.Warning => "StatusWarning",
                ResourceStatusIcon.Error => "StatusError",
                _ => "StatusNormal",
            },
            false);
    }

    // 任务开始时任务卡片弹出
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ResourceViewModel.StatusSummary) or nameof(ResourceViewModel.StatusIcon))
        {
            StatusMark.WhenSettled(ShowStatus);
        }
        else if (e.PropertyName == nameof(ResourceViewModel.HasTask) && ViewModel.HasTask)
        {
            MotionHelper.PlayCardEnter(TaskCard, TimeSpan.Zero);
        }
    }

    public string Separated(string text) => string.IsNullOrEmpty(text) ? "" : $" · {text}";

    public string PercentText(double percent) =>
        ((int)Math.Floor(percent)).ToString(CultureInfo.InvariantCulture) + "%";

    // 不让系统直接收起，改为带动画收起
    private void Banner_Closing(InfoBar sender, InfoBarClosingEventArgs args)
    {
        args.Cancel = true;
        ViewModel.CloseBanner();
    }

    private async void Repair_Click(object sender, RoutedEventArgs e)
    {
        var confirmed = await ConfirmAsync(
            "校验并修复",
            "将逐个校验全部游戏文件（约 100 GB），并重新下载有问题的文件。使用机械硬盘时可能需要十几分钟，期间无法启动游戏。",
            "开始校验");
        if (confirmed && ViewModel.RepairCommand.CanExecute(null))
        {
            await ViewModel.RepairCommand.ExecuteAsync(null);
        }
    }

    private async void Install_Click(object sender, RoutedEventArgs e) =>
        await GameDialogs.InstallAsync(XamlRoot, ActualTheme);

    private async void ManageBundles_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.CurrentInstall is { } info
            && await GameDialogs.ManageBundlesAsync(XamlRoot, ActualTheme, info))
        {
            await ViewModel.AfterBundlesChangedAsync();
        }
    }

    private async void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.GameDirectoryPath is { } directory
            && await GameDialogs.UninstallAsync(XamlRoot, ActualTheme, directory) is { } result)
        {
            await ViewModel.AfterUninstallAsync(result);
        }
    }

    private async void Cancel_Click(object sender, RoutedEventArgs e)
    {
        var confirmed = await ConfirmAsync(
            "取消任务",
            await ViewModel.CancelNoteAsync(),
            "取消任务");
        if (confirmed)
        {
            await ViewModel.CancelTaskAsync();
        }
    }

    private async Task<bool> ConfirmAsync(string title, string content, string primary)
    {
        var dialog = Dialogs.Create(title, content, primary, "返回", ContentDialogButton.Close);
        return await Dialogs.ShowAsync(dialog, this, "资源") == ContentDialogResult.Primary;
    }
}
