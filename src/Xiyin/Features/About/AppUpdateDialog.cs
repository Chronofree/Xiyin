using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Core.AppUpdate;
using Xiyin.Core.Resource;
using Xiyin.Services;

namespace Xiyin.Features.About;

public enum AppUpdateChoice
{
    Later,
    Ignore,
    Installing,
}

// 有新版本时的对话框：更新说明，立即更新 / 稍后提醒 / 忽略此版本；立即更新时在这里下载，下完自动重启
public sealed partial class AppUpdateDialog : ContentDialog
{
    private readonly AppRelease _release;
    private readonly AppUpdateCoordinator _coordinator;
    private readonly string? _blocker;
    private readonly string _title;
    private readonly HyperlinkButton _ignore = new() { Content = "忽略此版本", Padding = new Thickness(0) };
    private readonly StackPanel _progress = new() { Spacing = 4, Visibility = Visibility.Collapsed };
    private readonly ProgressBar _bar = new() { Maximum = 100 };
    private readonly TextBlock _progressText = new() { Style = LabelStyle };
    private readonly InfoBar _message = new() { IsClosable = false, IsOpen = false };
    private CancellationTokenSource? _download;

    public AppUpdateChoice Choice { get; private set; } = AppUpdateChoice.Later;

    private static Style LabelStyle => (Style)Application.Current.Resources["XiyinLabelStyle"];

    public AppUpdateDialog(AppRelease release, AppUpdateCoordinator coordinator)
    {
        _release = release;
        _coordinator = coordinator;
        _blocker = AppUpdateCoordinator.Blocker(release);
        _title = $"汐音有新版本 {AppVersions.Display(release.Version)}";

        Title = _title;
        SecondaryButtonText = "稍后提醒";
        DefaultButton = ContentDialogButton.Primary;

        var size = release.Package is { } package ? $" · 更新包 {ResourceText.Size(package.Size)}" : "";
        _ignore.Click += (_, _) =>
        {
            Choice = AppUpdateChoice.Ignore;
            Hide();
        };
        _progress.Children.Add(_bar);
        _progress.Children.Add(_progressText);

        Content = new StackPanel
        {
            Width = 440,
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = $"当前 {AppVersions.Display(coordinator.Updates.Current)}{size}", Style = LabelStyle },
                NotesView(release.Notes),
                _progress,
                _message,
                _ignore,
            },
        };

        if (_blocker is not null)
        {
            PrimaryButtonText = "打开下载页面";
            Show(_blocker, InfoBarSeverity.Informational);
        }
        else
        {
            PrimaryButtonText = "立即更新";
            if (coordinator.ResourceTaskRunning)
            {
                IsPrimaryButtonEnabled = false;
                Show("游戏更新进行中，完成或暂停后再更新。", InfoBarSeverity.Informational);
            }
        }

        PrimaryButtonClick += OnPrimaryButtonClick;
        Closing += OnClosing;
    }

    // 更新说明：文字原样显示，太长时滚动
    public static UIElement NotesView(string notes) => new ScrollViewer
    {
        MaxHeight = 280,
        Content = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(notes) ? "此版本未提供更新说明。" : notes.Trim(),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            LineHeight = 22,
        },
    };

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (_blocker is not null)
        {
            AppUpdateCoordinator.OpenPage(_release.PageUrl);
            return;
        }

        args.Cancel = true;
        _ = InstallAsync();
    }

    // 下载中关掉对话框就是取消下载；开始安装后不能关
    private void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs args)
    {
        if (Choice == AppUpdateChoice.Installing)
        {
            args.Cancel = true;
            return;
        }

        _download?.Cancel();
    }

    private async Task InstallAsync()
    {
        var total = _release.Package!.Size;
        Title = $"正在下载 {AppVersions.Display(_release.Version)}";
        IsPrimaryButtonEnabled = false;
        SecondaryButtonText = "取消";
        _ignore.Visibility = Visibility.Collapsed;
        _message.IsOpen = false;
        _progress.Visibility = Visibility.Visible;
        _bar.Value = 0;
        _progressText.Text = "下载完成后汐音会自动重启。";

        _download = new CancellationTokenSource();
        var progress = new Progress<long>(done =>
        {
            _bar.Value = total > 0 ? done * 100.0 / total : 0;
            _progressText.Text = $"{ResourceText.Size(done)} / {ResourceText.Size(total)} · 下载完成后汐音会自动重启";
        });

        try
        {
            var zip = await _coordinator.DownloadAsync(_release, progress, _download.Token);
            Choice = AppUpdateChoice.Installing;
            SecondaryButtonText = "";
            _bar.IsIndeterminate = true;
            _progressText.Text = "正在准备重启…";
            await _coordinator.InstallAsync(_release, zip);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e) when (e is AppUpdateException or IOException or UnauthorizedAccessException)
        {
            Choice = AppUpdateChoice.Later;
            Title = _title;
            _progress.Visibility = Visibility.Collapsed;
            _bar.IsIndeterminate = false;
            _ignore.Visibility = Visibility.Visible;
            PrimaryButtonText = "重试";
            IsPrimaryButtonEnabled = true;
            SecondaryButtonText = "稍后提醒";
            Show(ErrorText(e), InfoBarSeverity.Warning);
        }
    }

    private void Show(string text, InfoBarSeverity severity)
    {
        _message.Message = text;
        _message.Severity = severity;
        _message.IsOpen = true;
    }

    private static string ErrorText(Exception e) => (e as AppUpdateException)?.Error switch
    {
        AppUpdateError.Network => "下载中断，请检查网络后重试。",
        AppUpdateError.Corrupt => "下载的文件校验未通过，请重试。",
        AppUpdateError.InvalidPackage => "更新包内容无效，请到下载页面手动下载。",
        _ => "未能完成更新准备，请重试或到下载页面手动下载。",
    };
}
