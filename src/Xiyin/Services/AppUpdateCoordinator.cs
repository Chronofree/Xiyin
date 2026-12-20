using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Core.AppUpdate;
using Xiyin.Core.Logging;
using Xiyin.Core.Resource;
using Xiyin.Core.Storage;
using Xiyin.Features.About;

namespace Xiyin.Services;

// 汐音自己的更新：启动时清理、弹更新说明、每天第一次打开时检查，以及关于页的手动检查
public sealed class AppUpdateCoordinator(
    IAppUpdateService updates,
    AppPackageDownloader downloader,
    DataPaths paths,
    ResourceTaskMonitor resources,
    BackgroundLink background)
{
    // 等安装更新的进程完全退出再删 _update
    private static readonly TimeSpan CleanupDelay = TimeSpan.FromSeconds(5);

    private FrameworkElement? _root;
    private bool _dialogOpen;

    public IAppUpdateService Updates => updates;

    // 检查结果变了（界面线程）
    public event EventHandler? Changed;

    public bool ResourceTaskRunning => resources.Current?.Status == ResourceTaskStatus.Running;

    public void Start(MainWindow? window, IReadOnlyList<string> args)
    {
        _ = CleanupLaterAsync();
        if (window?.Content is not FrameworkElement root)
        {
            return;
        }

        _root = root;
        var failed = args.Any(a => a.Equals(ApplyUpdateRequest.FailedArgument, StringComparison.OrdinalIgnoreCase));
        if (root.XamlRoot is not null)
        {
            _ = StartupAsync(failed);
            return;
        }

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            root.Loaded -= OnLoaded;
            _ = StartupAsync(failed);
        }

        root.Loaded += OnLoaded;
    }

    // 更新失败的提示和更新说明优先；都没有时按需自动检查
    private async Task StartupAsync(bool failed)
    {
        try
        {
            if (failed)
            {
                await ShowFailedAsync();
                return;
            }

            if (updates.TakeNotes() is { } notes)
            {
                await ShowNotesAsync(notes);
                return;
            }

            if (!updates.ShouldAutoCheck())
            {
                return;
            }

            var check = await Task.Run(() => updates.CheckAsync());
            LogCheck(check);
            Changed?.Invoke(this, EventArgs.Empty);
            if (updates.ShouldPrompt(check) && check.Release is { } release)
            {
                await ShowUpdateAsync(release);
            }
        }
        catch (Exception e)
        {
            Log.Warning("更新", "启动时检查出错", e);
        }
    }

    // 关于页的“检查更新”：被忽略的版本也弹出
    public async Task<AppUpdateCheck> CheckManuallyAsync()
    {
        var check = await Task.Run(() => updates.CheckAsync());
        LogCheck(check);
        Changed?.Invoke(this, EventArgs.Empty);
        if (check is { State: AppUpdateState.Available, Release: { } release })
        {
            await ShowUpdateAsync(release);
        }

        return check;
    }

    public async Task ShowUpdateAsync(AppRelease release)
    {
        var dialog = new AppUpdateDialog(release, this);
        await ShowAsync(dialog);
        if (dialog.Choice == AppUpdateChoice.Ignore)
        {
            updates.Ignore(release.Version);
        }
    }

    // 不能自动安装的原因；可以时为 null
    public static string? Blocker(AppRelease release) =>
        release.Package?.Sha256 is null
            ? "这个版本没有可以自动安装的更新包，请到下载页面手动下载。"
            : !AppUpdateInstaller.CanWrite(AppContext.BaseDirectory)
                ? "汐音所在的文件夹不能写入，无法自动更新，请到下载页面手动下载。"
                : null;

    public async Task<string> DownloadAsync(AppRelease release, IProgress<long> progress, CancellationToken cancellationToken)
    {
        var version = AppVersions.Display(release.Version);
        Log.Info("更新", $"开始下载 {version}");
        try
        {
            var zip = await downloader.DownloadAsync(
                release.Package!,
                Path.Combine(paths.AppUpdateDirectory, version),
                progress,
                cancellationToken);
            Log.Info("更新", $"{version} 下载完成");
            return zip;
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            Log.Warning("更新", $"{version} 下载失败", e);
            throw;
        }
    }

    // 解压到 _update，存下更新说明，然后重启进入安装更新
    public async Task InstallAsync(AppRelease release, string zip)
    {
        try
        {
            var staging = await Task.Run(() => AppUpdateInstaller.Stage(zip, AppContext.BaseDirectory));
            Log.Info("更新", "更新包已解压");
            updates.SaveNotes(release);
            UpdateApplier.Launch(staging, background);
        }
        catch (Exception e)
        {
            Log.Warning("更新", "解压更新包失败", e);
            throw;
        }
    }

    private static void LogCheck(AppUpdateCheck check) =>
        Log.Info("更新", check.Release is { } release
            ? $"检查结果：{check.State} {AppVersions.Display(release.Version)}"
            : $"检查结果：{check.State}");

    public static void OpenPage(string? url) =>
        Process.Start(new ProcessStartInfo
        {
            FileName = string.IsNullOrEmpty(url) ? GitHubReleaseSource.ReleasesPage : url,
            UseShellExecute = true,
        })?.Dispose();

    private async Task ShowNotesAsync(AppUpdateNotes notes)
    {
        var version = AppVersions.Display(notes.Version);
        var dialog = new ContentDialog
        {
            Title = $"已更新到 {version}",
            Content = AppUpdateDialog.NotesView(notes.Notes),
            PrimaryButtonText = "在网页上查看",
            CloseButtonText = "知道了",
            DefaultButton = ContentDialogButton.Close,
        };
        if (await ShowAsync(dialog) == ContentDialogResult.Primary)
        {
            OpenPage($"{GitHubReleaseSource.ReleasesPage}/tag/v{version}");
        }
    }

    private async Task ShowFailedAsync()
    {
        var dialog = new ContentDialog
        {
            Title = "更新没有完成",
            Content = $"已恢复到 {AppVersions.Display(updates.Current)}。可以稍后再试，或到下载页面手动下载。",
            PrimaryButtonText = "打开下载页面",
            CloseButtonText = "知道了",
            DefaultButton = ContentDialogButton.Close,
        };
        if (await ShowAsync(dialog) == ContentDialogResult.Primary)
        {
            OpenPage(null);
        }
    }

    private async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        if (_root?.XamlRoot is not { } xamlRoot || _dialogOpen)
        {
            return ContentDialogResult.None;
        }

        dialog.XamlRoot = xamlRoot;
        dialog.RequestedTheme = _root.ActualTheme;
        dialog.Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"];
        _dialogOpen = true;
        try
        {
            return await dialog.ShowAsync();
        }
        catch (Exception e)
        {
            Log.Warning("更新", "对话框没能显示", e);
            return ContentDialogResult.None;
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    // 删掉上次更新留下的 _old、_update，以及已经装好的版本的更新包
    private async Task CleanupLaterAsync()
    {
        await Task.Delay(CleanupDelay);
        await Task.Run(() =>
        {
            AppUpdateInstaller.Cleanup(AppContext.BaseDirectory);
            try
            {
                if (!Directory.Exists(paths.AppUpdateDirectory))
                {
                    return;
                }

                foreach (var folder in Directory.EnumerateDirectories(paths.AppUpdateDirectory))
                {
                    if (AppVersions.Parse(Path.GetFileName(folder)) is not { } version || version <= updates.Current)
                    {
                        Directory.Delete(folder, recursive: true);
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        });
    }
}
