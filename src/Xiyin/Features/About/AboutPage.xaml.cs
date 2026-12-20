using System.Diagnostics;
using System.Numerics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Xiyin.Core.About;
using Xiyin.Core.AppUpdate;
using Xiyin.Core.Gacha;
using Xiyin.Core.Logging;
using Xiyin.Core.Resource;
using Xiyin.Core.Storage;
using Xiyin.Services;
using Xiyin.Themes;
using DropShadow = Microsoft.UI.Composition.DropShadow;
using Shape = Microsoft.UI.Xaml.Shapes.Shape;

namespace Xiyin.Features.About;

// 关于页：内容都是固定的，不需要视图模型
public sealed partial class AboutPage : Page
{
    private const int MaxStaggered = 4;

    private const string LogDescription = "记录运行情况和错误，只保存在本机，不包含账号信息";

    private readonly AppUpdateCoordinator _updates = App.Services.GetRequiredService<AppUpdateCoordinator>();
    private readonly string _logFolder = App.Services.GetRequiredService<DataPaths>().LogDirectory;
    private DropShadow? _glow;
    private SolidColorBrush? _glowBrush;
    private long _glowToken;

    public AboutPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Build();
            PlayEnter();
            _updates.Changed += OnUpdatesChanged;
            RefreshUpdate();
            LogHint.Text = "";
            _ = RefreshLogUsageAsync();
        };
        Unloaded += (_, _) => _updates.Changed -= OnUpdatesChanged;
    }

    public string AppVersion { get; } = GachaTransfer.EntryVersion();

    public string Tagline => AboutInfo.Tagline;

    public string CopyrightLine => $"{AboutInfo.Copyright} · {AboutInfo.License}";

    public string LegalText => AboutInfo.Disclaimer + AboutInfo.Privacy;

    // 页面是缓存的，只在第一次进入时生成
    private void Build()
    {
        if (ComponentPanel.Children.Count > 0)
        {
            return;
        }

        AppIconImage.Source = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.png")));
        foreach (var link in AboutInfo.Components)
        {
            ComponentPanel.Children.Add(CreateChip(link, showLicense: true));
        }

        foreach (var link in AboutInfo.Credits)
        {
            CreditPanel.Children.Add(CreateChip(link, showLicense: false));
        }
    }

    private void PlayEnter()
    {
        for (var i = 0; i < ContentPanel.Children.Count; i++)
        {
            MotionHelper.PlayCardEnter(ContentPanel.Children[i], Motion.CardStagger / 2 * Math.Min(i, MaxStaggered));
        }
    }

    // 胶囊标签：名称 + 许可证，悬停显示许可证和说明，点击打开项目页
    private Button CreateChip(AboutLink link, bool showLicense)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        content.Children.Add(new TextBlock { Text = link.Name, Style = (Style)Resources["AboutChipNameStyle"] });
        if (showLicense && link.License is { } license)
        {
            content.Children.Add(new TextBlock { Text = license, Style = (Style)Resources["AboutChipLicenseStyle"] });
        }

        var button = new Button { Content = content, Style = (Style)Resources["AboutChipStyle"], Tag = link.Url };
        if (link.ToolTip.Length > 0)
        {
            ToolTipService.SetToolTip(button, link.ToolTip);
        }

        AutomationProperties.SetName(button, link.Name);
        button.Click += Chip_Click;
        return button;
    }

    private static void Chip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string url })
        {
            Open(url);
        }
    }

    private void Project_Click(object sender, RoutedEventArgs e) => Open(AboutInfo.ProjectUrl);

    // 网址或文件夹，用系统默认方式打开
    private static void Open(string target) =>
        Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true })?.Dispose();

    // ===== 日志 =====

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    private async Task RefreshLogUsageAsync()
    {
        var (files, bytes) = await Task.Run(() => LogFiles.Usage(_logFolder));
        LogSummary.Text = files == 0 ? $"{LogDescription} · 暂无日志" : $"{LogDescription} · 占用 {ResourceText.Size(bytes)}";
    }

    private void OpenLogs_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_logFolder);
        Open(_logFolder);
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
                LogHint.Text = "没有可以导出的日志";
                return;
            }

            Log.Info("日志", $"已导出 {count} 个文件");
            LogHint.Text = $"已导出到桌面：{Path.GetFileName(zip)}";
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{zip}\"") { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning("日志", "导出失败", ex);
            LogHint.Text = "导出失败，桌面可能不能写入";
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
            LogHint.Text = "没有可以清理的日志，今天的日志会保留";
            return;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = "清理日志",
            Content = $"将删除 {files} 个日志文件，释放约 {ResourceText.Size(bytes)}。今天正在写入的日志会保留。",
            PrimaryButtonText = "清理",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Close,
        };

        try
        {
            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }
        }
        catch (Exception ex)
        {
            Log.Warning("日志", "确认框没能显示", ex);
            return;
        }

        ClearLogsButton.IsEnabled = false;
        try
        {
            var removed = await Task.Run(() => LogFiles.Clear(_logFolder, Today));
            Log.Info("日志", $"已清理 {removed} 个文件");
            LogHint.Text = removed < files ? $"已清理 {removed} 个文件，有些文件正在使用，没能删除" : $"已清理 {removed} 个文件";
            await RefreshLogUsageAsync();
        }
        finally
        {
            ClearLogsButton.IsEnabled = true;
        }
    }

    // ===== 检查更新 =====

    private void OnUpdatesChanged(object? sender, EventArgs e) => RefreshUpdate();

    private void RefreshUpdate()
    {
        var last = _updates.Updates.Last;
        UpdateStatus.Text = last switch
        {
            null => "",
            { State: AppUpdateState.Available, Release: { } release } => $"有新版本 {AppVersions.Display(release.Version)}",
            { State: AppUpdateState.UpToDate } check => $"已是最新版本 · 检查于 {check.CheckedAt.ToLocalTime():HH:mm}",
            _ => "检查失败，可以稍后再试或手动下载",
        };
        CheckUpdateButton.Content = last?.State == AppUpdateState.Available ? "查看更新" : "检查更新";
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        UpdateHint.Visibility = Visibility.Collapsed;
        if (_updates.Updates.Last is { State: AppUpdateState.Available, Release: { } release })
        {
            await _updates.ShowUpdateAsync(release);
            return;
        }

        var wait = _updates.Updates.ManualWait();
        if (wait > TimeSpan.Zero)
        {
            UpdateHint.Text = $"刚刚检查过，请 {Math.Ceiling(wait.TotalSeconds)} 秒后再试";
            UpdateHint.Visibility = Visibility.Visible;
            return;
        }

        CheckUpdateButton.IsEnabled = false;
        UpdateStatus.Text = "正在检查更新…";
        try
        {
            await _updates.CheckManuallyAsync();
        }
        finally
        {
            CheckUpdateButton.IsEnabled = true;
            RefreshUpdate();
        }
    }

    // ===== 图标下方的柔光 =====

    private void AppIconImage_ImageOpened(object sender, RoutedEventArgs e)
    {
        if (_glow is not null)
        {
            return;
        }

        var compositor = ElementCompositionPreview.GetElementVisual(IconGlowHost).Compositor;
        _glow = compositor.CreateDropShadow();
        _glow.BlurRadius = 20;
        _glow.Offset = new Vector3(0, 6, 0);
        _glow.Mask = AppIconImage.GetAlphaMask();

        var visual = compositor.CreateSpriteVisual();
        visual.Size = new Vector2((float)AppIconImage.Width, (float)AppIconImage.Height);
        visual.Shadow = _glow;
        ElementCompositionPreview.SetElementChildVisual(IconGlowHost, visual);

        GlowSource.RegisterPropertyChangedCallback(Shape.FillProperty, (_, _) => WatchGlowBrush());
        WatchGlowBrush();
    }

    // 和主页开始游戏的柔光相同：换主题色时跟着渐变，切换深浅主题时换画刷
    private void WatchGlowBrush()
    {
        _glowBrush?.UnregisterPropertyChangedCallback(SolidColorBrush.ColorProperty, _glowToken);
        _glowBrush = GlowSource.Fill as SolidColorBrush;
        if (_glowBrush is not null)
        {
            _glowToken = _glowBrush.RegisterPropertyChangedCallback(SolidColorBrush.ColorProperty, (_, _) => UpdateGlowColor());
        }

        UpdateGlowColor();
    }

    private void UpdateGlowColor()
    {
        if (_glow is not null && _glowBrush is not null)
        {
            var color = _glowBrush.Color;
            _glow.Color = ColorHelper.FromArgb(0x80, color.R, color.G, color.B);
        }
    }
}
