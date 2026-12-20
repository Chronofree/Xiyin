using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.Windows.System.Power;
using WinRT.Interop;
using Xiyin.Core.Game;
using Xiyin.Core.Logging;
using Xiyin.Core.Theming;
using Xiyin.Core.Wallpaper;
using Xiyin.Core.Windowing;
using Xiyin.Services;
using Xiyin.Shell;

namespace Xiyin;

public sealed partial class MainWindow : Window
{
    private readonly ThemeService _themeService;
    private readonly WallpaperService _wallpaperService;
    private readonly IWallpaperSettings _wallpaperSettings;
    private readonly IGameWatcher _gameWatcher;
    private bool _wallpaperRequested;

    private (string? Video, VideoAction Action)? _lastVideo;

    private bool _lastWindowShown = false;

    private double _minimumSizeScale;

    private bool _closeAllowed;

    private bool _released;

    private XamlRoot? _xamlRoot;

    private readonly IWindowSettings _windowSettings;

    private PixelRect? _normalBounds;

    private double _normalScale = 1.0;

    private bool _lastMaximized;

    private bool _maximizeOnShow;

    public event EventHandler? CloseRequested;

    public MainWindow(
        ThemeService themeService,
        WallpaperService wallpaperService,
        IWallpaperSettings wallpaperSettings,
        IGameWatcher gameWatcher,
        IWindowSettings windowSettings)
    {
        _themeService = themeService;
        _wallpaperService = wallpaperService;
        _wallpaperSettings = wallpaperSettings;
        _gameWatcher = gameWatcher;
        _windowSettings = windowSettings;

        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon("Assets/AppIcon.ico");

        ApplyInitialSize();
        HookSizing();

        RootGrid.Loaded += OnRootGridLoaded;
        Island.ItemInvoked += OnIslandItemInvoked;
        VisibilityChanged += OnVisibilityChanged;
        Closed += OnClosed;

        themeService.Applied += OnThemeApplied;
        themeService.ThemeTransition = PlayThemeTransitionAsync;

        wallpaperService.ImageChanged += OnWallpaperImageChanged;
        wallpaperService.VideoChanged += OnWallpaperVideoChanged;
        wallpaperService.ManualPauseChanged += OnManualPauseChanged;
        wallpaperService.AccentChanged += OnWallpaperAccentChanged;
        wallpaperService.SloganChanged += OnWallpaperSloganChanged;

        gameWatcher.Changed += OnGameChanged;

        PowerManager.EnergySaverStatusChanged += OnEnergySaverStatusChanged;

        themeService.SetWallpaperAccent(wallpaperService.CurrentAccent);

        AppWindow.Changed += OnAppWindowChanged;
        AppWindow.Closing += OnAppWindowClosing;

        // 启动时显示主页
        NavigateTo(AppPage.Home);
    }

    // ===================== 窗口内元素的事件 =====================

    private void OnRootGridLoaded(object sender, RoutedEventArgs e)
    {
        RootGrid.Loaded -= OnRootGridLoaded;

        _xamlRoot = RootGrid.XamlRoot;
        _xamlRoot.Changed += OnXamlRootChanged;
    }

    private void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) =>
        UpdateMinimumSize(sender.RasterizationScale);

    private void OnIslandItemInvoked(object? sender, AppPage page) => NavigateTo(page);

    private void OnVisibilityChanged(object sender, WindowVisibilityChangedEventArgs args) =>
        OnWindowStateMayHaveChanged();

    private void OnClosed(object sender, WindowEventArgs args) => Unsubscribe();

    // ===================== 关闭 =====================

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_closeAllowed)
        {
            return;
        }

        args.Cancel = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    public void CloseNow()
    {
        _closeAllowed = true;
        Close();
    }

    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly IntPtr HwndNoTopmost = new(-2);
    private const uint SwpNoSizeMoveActivate = 0x0001 | 0x0002 | 0x0010;

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    public void BringToFront()
    {
        var hwnd = WindowNative.GetWindowHandle(this);
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        AppWindow.Show();
        Activate();
        if (SetForegroundWindow(hwnd))
        {
            return;
        }

        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } minimized)
        {
            minimized.Restore(false);
        }

        SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoSizeMoveActivate);
        SetWindowPos(hwnd, HwndNoTopmost, 0, 0, 0, 0, SwpNoSizeMoveActivate);
        Log.Info("窗口", "没有前台权限，显示在最上层");
    }

    public async Task<CloseAction?> AskCloseActionAsync()
    {
        BringToFront();

        var dialog = new Microsoft.UI.Xaml.Controls.ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            RequestedTheme = RootGrid.ActualTheme,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = "关闭窗口",
            Content = "选择“后台继续运行”，汐音会留在托盘里继续检测游戏、记录游戏时长，可以从托盘图标重新打开。这个选择会被记住，可以在设置中更改。",
            PrimaryButtonText = "后台继续运行",
            SecondaryButtonText = "退出汐音",
            CloseButtonText = "取消",
            DefaultButton = Microsoft.UI.Xaml.Controls.ContentDialogButton.Primary,
        };

        try
        {
            var result = await dialog.ShowAsync();
            return result switch
            {
                Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary => CloseAction.Tray,
                Microsoft.UI.Xaml.Controls.ContentDialogResult.Secondary => CloseAction.Exit,
                _ => null,
            };
        }
        catch (Exception ex)
        {
            Log.Warning("窗口", "关闭询问没能显示", ex);
            return null;
        }
    }

    private void Unsubscribe()
    {
        if (_released)
        {
            return;
        }

        _released = true;

        UnhookSizing();

        _themeService.Applied -= OnThemeApplied;
        _wallpaperService.ImageChanged -= OnWallpaperImageChanged;
        _wallpaperService.VideoChanged -= OnWallpaperVideoChanged;
        _wallpaperService.ManualPauseChanged -= OnManualPauseChanged;
        _wallpaperService.AccentChanged -= OnWallpaperAccentChanged;
        _wallpaperService.SloganChanged -= OnWallpaperSloganChanged;
        _gameWatcher.Changed -= OnGameChanged;
        PowerManager.EnergySaverStatusChanged -= OnEnergySaverStatusChanged;
        AppWindow.Changed -= OnAppWindowChanged;
        AppWindow.Closing -= OnAppWindowClosing;
    }

    // ===================== 服务事件 =====================

    // 第一次应用外观时窗口已就绪，显示壁纸
    private void OnThemeApplied(object? sender, AppearanceOptions options)
    {
        _themeService.Applied -= OnThemeApplied;
        ShowWallpaper();
    }

    private async void OnWallpaperImageChanged(object? sender, string? path) => await Wallpaper.ShowAsync(path);

    private void OnWallpaperVideoChanged(object? sender, string? path) => UpdateVideo();

    private void OnWallpaperSloganChanged(object? sender, string? path) => _ = Wallpaper.ShowSloganAsync(path);

    private void OnManualPauseChanged(object? sender, EventArgs e) => UpdateVideo();

    private void OnWallpaperAccentChanged(object? sender, RgbColor? accent) =>
        _themeService.SetWallpaperAccent(accent);

    private void OnGameChanged(object? sender, GameEvent e)
    {
        Log.Info("游戏", $"游戏会话 {e.Kind}");
        DispatcherQueue.TryEnqueue(UpdateVideo);
    }

    // ===================== 壁纸和页面 =====================

    private void ShowWallpaper()
    {
        if (_wallpaperService.CurrentImagePath is { } path)
        {
            _ = Wallpaper.ShowAsync(path);
            _ = Wallpaper.ShowSloganAsync(_wallpaperService.CurrentSloganPath);
        }
        else if (!_wallpaperRequested)
        {
            _wallpaperRequested = true;
            _ = _wallpaperService.RefreshAsync();
        }

        UpdateVideo();
    }

    public void NavigateTo(AppPage page)
    {
        var pageType = AppPages.Get(page).PageType;
        if (ContentFrame.Content?.GetType() == pageType)
        {
            return;
        }

        ContentFrame.Navigate(pageType, null, new SuppressNavigationTransitionInfo());
        Island.Select(page);

        Wallpaper.SetBlurred(page != AppPage.Home);

        UpdateVideo();
    }
}