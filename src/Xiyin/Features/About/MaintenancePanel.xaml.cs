using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Controls;
using Xiyin.Core.Logging;
using Xiyin.Core.Resource;
using Xiyin.Core.Storage;
using Xiyin.Themes;

namespace Xiyin.Features.About;

// 关于页的“应用维护”：缓存、日志和数据备份；操作结果写在各项的说明里
public sealed partial class MaintenancePanel : UserControl
{
    private const string LogDescription = "记录运行状态与错误信息，仅保存在本机，不含账号信息";

    private readonly ICacheCleaner _cleaner = App.Services.GetRequiredService<ICacheCleaner>();
    private readonly IDatabaseBackup _backup = App.Services.GetRequiredService<IDatabaseBackup>();
    private readonly string _logFolder = App.Services.GetRequiredService<DataPaths>().LogDirectory;

    private bool _expanded;
    private bool _clearing;

    public MaintenancePanel()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
    }

    // 明细展开或收起后，下面的内容从原来的位置移过来；参数是原位置的偏移
    public event Action<float>? ContentMoved;

    private void Refresh()
    {
        SetExpanded(false);
        CacheDetails.Visibility = Visibility.Collapsed;
        _ = RefreshCacheAsync();
        _ = RefreshLogUsageAsync();
        _ = RefreshBackupAsync();
    }

    // ===== 缓存 =====

    private async Task RefreshCacheAsync()
    {
        var usage = await Task.Run(_cleaner.Measure);
        CacheSummary.Text = CacheText.Summary(usage.Total);
        foreach (var kind in Enum.GetValues<CacheKind>())
        {
            DetailOf(kind).Text = CacheText.Detail(kind, usage[kind]);
        }
    }

    private TextBlock DetailOf(CacheKind kind) => kind switch
    {
        CacheKind.Wallpaper => WallpaperDetail,
        CacheKind.CommunityImage => ImageDetail,
        _ => ScreenshotDetail,
    };

    private void ClearAll_Click(object sender, RoutedEventArgs e) => _ = ClearAsync(null);

    private void ClearWallpaper_Click(object sender, RoutedEventArgs e) => _ = ClearAsync(CacheKind.Wallpaper);

    private void ClearImages_Click(object sender, RoutedEventArgs e) => _ = ClearAsync(CacheKind.CommunityImage);

    private void ClearScreenshots_Click(object sender, RoutedEventArgs e) => _ = ClearAsync(CacheKind.Screenshot);

    // kind 为 null 时全部清除
    private async Task ClearAsync(CacheKind? kind)
    {
        if (_clearing)
        {
            return;
        }

        _clearing = true;
        try
        {
            var result = await Task.Run(() => kind is { } one ? _cleaner.ClearKind(one) : _cleaner.Clear());
            await RefreshCacheAsync();

            var notice = CacheText.Cleared(result);
            var target = kind is { } cleared ? DetailOf(cleared) : CacheSummary;
            target.Text = notice.Text.Length > 0 ? $"{notice.Title} · {notice.Text}" : notice.Title;
        }
        finally
        {
            _clearing = false;
        }
    }

    private async void Expand_Click(object sender, RoutedEventArgs e)
    {
        SetExpanded(!_expanded);
        if (_expanded)
        {
            var wasHidden = CacheDetails.Visibility == Visibility.Collapsed;
            CacheDetails.Visibility = Visibility.Visible;
            MotionHelper.AnimateOpacity(CacheDetails, 0f, 1f, Motion.Standard);
            if (wasHidden)
            {
                CacheDetails.UpdateLayout();
                MoveBelow(-(float)CacheDetails.ActualHeight);
            }

            return;
        }

        MotionHelper.FadeTo(CacheDetails, 0f, Motion.Fast);
        if (MotionHelper.AnimationsEnabled)
        {
            await Task.Delay(Motion.Fast);
        }

        // 淡出时又点了展开，或已经收起
        if (_expanded || CacheDetails.Visibility == Visibility.Collapsed)
        {
            return;
        }

        var height = (float)CacheDetails.ActualHeight;
        CacheDetails.Visibility = Visibility.Collapsed;
        MoveBelow(height);
    }

    private void SetExpanded(bool expanded)
    {
        _expanded = expanded;
        var text = expanded ? "收起" : "展开";
        ExpandButton.Content = text;
        AutomationProperties.SetName(ExpandButton, $"{text}缓存明细");
    }

    private void MoveBelow(float offset)
    {
        MotionHelper.PlayMoveFrom(LogRow, offset);
        MotionHelper.PlayMoveFrom(BackupRow, offset);
        ContentMoved?.Invoke(offset);
    }

    // ===== 日志 =====

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    private async Task RefreshLogUsageAsync()
    {
        var (files, bytes) = await Task.Run(() => LogFiles.Usage(_logFolder));
        LogSummary.Text = files == 0 ? $"{LogDescription}；暂无日志" : $"{LogDescription}；已占用 {ResourceText.Size(bytes)}";
    }

    private void OpenLogs_Click(object sender, RoutedEventArgs e) => OpenFolder(_logFolder);

    private static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true })?.Dispose();
    }

    // 导出最近 3 天的日志到桌面，并在资源管理器里选中
    private async void ExportLogs_Click(object sender, RoutedEventArgs e)
    {
        var zip = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            $"汐音日志-{DateTime.Now:yyyyMMdd-HHmm}.zip");
        ExportLogsButton.IsEnabled = false;
        try
        {
            Log.Flush();
            var count = await Task.Run(() => LogFiles.Export(_logFolder, zip, Today));
            if (count == 0)
            {
                LogSummary.Text = "暂无可导出的日志";
                return;
            }

            Log.Info("日志", $"已导出 {count} 个文件");
            LogSummary.Text = $"已导出至桌面：{Path.GetFileName(zip)}";
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{zip}\"") { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning("日志", "导出失败", ex);
            LogSummary.Text = "导出失败，请确认桌面可以写入";
        }
        finally
        {
            ExportLogsButton.IsEnabled = true;
        }
    }

    // 清理前确认；今天正在写入的日志保留
    private async void ClearLogs_Click(object sender, RoutedEventArgs e)
    {
        var (files, bytes) = await Task.Run(() => LogFiles.Usage(_logFolder, Today));
        if (files == 0)
        {
            LogSummary.Text = "暂无可清理的日志，当天的日志将保留";
            return;
        }

        var dialog = Dialogs.Create(
            "清理日志",
            $"将删除 {files} 个日志文件，释放约 {ResourceText.Size(bytes)} 空间。当天的日志将保留。",
            "清理",
            defaultButton: ContentDialogButton.Close);
        if (await Dialogs.ShowAsync(dialog, this, "日志") != ContentDialogResult.Primary)
        {
            return;
        }

        ClearLogsButton.IsEnabled = false;
        try
        {
            var removed = await Task.Run(() => LogFiles.Clear(_logFolder, Today));
            Log.Info("日志", $"已清理 {removed} 个文件");
            LogSummary.Text = removed < files ? $"已清理 {removed} 个文件，部分文件正在使用，未能删除" : $"已清理 {removed} 个文件";
        }
        finally
        {
            ClearLogsButton.IsEnabled = true;
        }
    }

    // ===== 数据备份 =====

    private async Task RefreshBackupAsync()
    {
        try
        {
            BackupSummary.Text = BackupText.Summary(await Task.Run(_backup.Latest));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning("备份", "读取备份文件夹失败", e);
            BackupSummary.Text = BackupText.Summary(null);
        }
    }

    // 备份里有账号信息，打开前提醒
    private async void OpenBackups_Click(object sender, RoutedEventArgs e)
    {
        var dialog = Dialogs.Create("打开备份文件夹", "备份中包含 UID 和加密的登录信息，请勿发送给他人。反馈问题时请导出日志，不需要备份。", "打开");
        if (await Dialogs.ShowAsync(dialog, this, "备份") == ContentDialogResult.Primary)
        {
            OpenFolder(_backup.Folder);
        }
    }

    private async void Backup_Click(object sender, RoutedEventArgs e)
    {
        BackupButton.IsEnabled = false;
        try
        {
            var problem = BackupText.Problem(await Task.Run(_backup.RunNow));
            if (problem.Length > 0)
            {
                BackupSummary.Text = problem;
            }
            else
            {
                await RefreshBackupAsync();
            }
        }
        finally
        {
            BackupButton.IsEnabled = true;
        }
    }
}
