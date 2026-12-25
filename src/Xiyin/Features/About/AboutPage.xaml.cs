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
using Xiyin.Services;
using Xiyin.Themes;
using DropShadow = Microsoft.UI.Composition.DropShadow;
using Shape = Microsoft.UI.Xaml.Shapes.Shape;

namespace Xiyin.Features.About;

// 关于页：内容都是固定的，不需要视图模型
public sealed partial class AboutPage : Page
{
    private const int MaxStaggered = 4;

    private readonly AppUpdateCoordinator _updates = App.Services.GetRequiredService<AppUpdateCoordinator>();
    private DropShadow? _glow;
    private SolidColorBrush? _glowBrush;
    private long _glowToken;

    public AboutPage()
    {
        InitializeComponent();
        Maintenance.ContentMoved += offset => MotionHelper.PlayMoveFrom(LegalTextBlock, offset);
        Loaded += (_, _) =>
        {
            Build();
            PlayEnter();
            _updates.Changed += OnUpdatesChanged;
            RefreshUpdate();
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

    private static void Open(string url) =>
        Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true })?.Dispose();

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
            _ => "检查失败，请稍后重试或手动下载",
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
            UpdateHint.Text = $"检查过于频繁，请在 {Math.Ceiling(wait.TotalSeconds)} 秒后重试";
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
