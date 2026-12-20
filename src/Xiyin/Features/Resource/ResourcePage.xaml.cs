using System.ComponentModel;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Core.Logging;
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
            ViewModel.PropertyChanged += OnViewModelPropertyChanged;
            ViewModel.Activate();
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

    // 任务开始时任务卡片弹出
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ResourceViewModel.HasTask) && ViewModel.HasTask)
        {
            MotionHelper.PlayCardEnter(TaskCard, TimeSpan.Zero);
        }
    }

    public string Separated(string text) => string.IsNullOrEmpty(text) ? "" : $" · {text}";

    public string PercentText(double percent) =>
        ((int)Math.Floor(percent)).ToString(CultureInfo.InvariantCulture) + "%";

    private void Banner_CloseButtonClick(InfoBar sender, object args) => ViewModel.BannerClosed();

    private async void Repair_Click(object sender, RoutedEventArgs e)
    {
        var confirmed = await ConfirmAsync(
            "校验并修复",
            "逐个核对全部游戏文件（约 100 GB），有问题的文件重新下载。机械硬盘上可能要十几分钟；进行中不能启动游戏。",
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
        if (ViewModel.CurrentInstall is { } info)
        {
            await GameDialogs.ManageBundlesAsync(XamlRoot, ActualTheme, info);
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
            "已下载的文件会保留在临时目录，下次更新时继续使用。",
            "取消任务");
        if (confirmed)
        {
            await ViewModel.CancelTaskAsync();
        }
    }

    private async Task<bool> ConfirmAsync(string title, string content, string primary)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = title,
            Content = content,
            PrimaryButtonText = primary,
            CloseButtonText = "返回",
            DefaultButton = ContentDialogButton.Close,
        };

        try
        {
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
        catch (Exception ex)
        {
            Log.Warning("资源", "确认框没能显示", ex);
            return false;
        }
    }
}
