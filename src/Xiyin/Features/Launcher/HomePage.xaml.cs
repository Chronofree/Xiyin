using System.ComponentModel;
using System.Numerics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using DropShadow = Microsoft.UI.Composition.DropShadow;
using Xiyin.Core.Home;
using Xiyin.Features.Resource;
using Xiyin.Shell;
using Xiyin.Themes;

namespace Xiyin.Features.Launcher;

public sealed partial class HomePage : Page
{
    private bool _isPointerInVideoStrip;

    private DropShadow? _glow;
    private SolidColorBrush? _glowBrush;
    private long _glowToken;

    public HomeViewModel ViewModel { get; } = App.Services.GetRequiredService<HomeViewModel>();

    public HomePage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.NoticeRaised += (_, notice) => Toast.Show(notice);
        ViewModel.ReminderRaised += (_, e) => ShowReminder(e);
        TodoFlyout.Opened += (_, _) => VisualStateManager.GoToState(this, "TodoOpened", false);
        TodoFlyout.Closed += (_, _) => VisualStateManager.GoToState(this, "TodoClosed", false);
        TodoToast.Clicked += (_, target) => OpenReminder(target);
        TodoPanel.PageRequested += (_, page) =>
        {
            TodoFlyout.Hide();
            AppNavigation.Go(page);
        };
        ViewModel.ResourceNoticeRaised += (_, notice) => Toast.Show(notice, AppPage.Resource);
        ViewModel.GameMissing += (_, _) => ShowGameChoices();
        ViewModel.ChooseMode = (operation, check, free) => GameDialogs.ChooseModeAsync(XamlRoot, ActualTheme, operation, check, free);

        MotionHelper.AddPressFeedback(StartButton);
        StartButton.PointerEntered += (_, _) => StartRing.IsOrbiting = true;
        StartButton.PointerExited += (_, _) => StartRing.IsOrbiting = false;
        StartButton.PointerCaptureLost += (_, _) => StartRing.IsOrbiting = false;
        MotionHelper.AddPressFeedback(ResourceButton);
        ResourceButton.PointerEntered += (_, _) => ViewModel.IsResourceHovered = true;
        ResourceButton.PointerExited += (_, _) => ViewModel.IsResourceHovered = false;
        ResourceButton.PointerCaptureLost += (_, _) => ViewModel.IsResourceHovered = false;
        MotionHelper.AddPressFeedback(VideoButton);

        VideoStrip.PointerEntered += (_, _) => SetPointerInVideoStrip(true);
        VideoStrip.PointerExited += (_, _) => SetPointerInVideoStrip(false);
        VideoButton.GotFocus += (_, _) => UpdateVideoStrip();
        VideoButton.LostFocus += (_, _) => UpdateVideoStrip();
    }

    // ===== 待办 =====

    // 待办在左下角弹出，签到失败和其他提示一样在右下角
    private void ShowReminder(HomeNotice reminder)
    {
        if (reminder.Target == HomeNoticeTarget.AccountInfo)
        {
            Toast.Show(reminder.Notice, AppPage.AccountInfo);
        }
        else if (!TodoFlyout.IsOpen)
        {
            TodoToast.Show(reminder.Notice, reminder.Target);
        }
    }

    private void OpenReminder(HomeNoticeTarget target)
    {
        if (target == HomeNoticeTarget.Gacha)
        {
            AppNavigation.Go(AppPage.Gacha);
        }
        else
        {
            OpenTodos();
        }
    }

    private void OpenTodos()
    {
        TodoToast.Hide();
        ViewModel.PrepareRedeem();
        TodoFlyout.ShowAt(TodoAnchor);
    }

    private void Todo_Click(object sender, RoutedEventArgs e) => OpenTodos();

    // 没找到游戏：安装，或选择已安装的游戏
    private void ShowGameChoices()
    {
        var install = new MenuFlyoutItem { Text = "安装游戏…" };
        install.Click += async (_, _) => await GameDialogs.InstallAsync(XamlRoot, ActualTheme);
        var choose = new MenuFlyoutItem { Text = "选择已安装的游戏…" };
        choose.Click += async (_, _) => await ViewModel.ChooseGameDirectoryAsync();

        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.TopEdgeAlignedRight };
        menu.Items.Add(install);
        menu.Items.Add(choose);
        menu.ShowAt(StartButton);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!MotionHelper.AnimationsEnabled)
        {
            VideoStrip.OpacityTransition = null;
        }

        ViewModel.Activate();
        VisualStateManager.GoToState(this, ViewModel.GameStateName, false);
        VisualStateManager.GoToState(this, ViewModel.ResourceButtonStateName, false);
        VisualStateManager.GoToState(this, ViewModel.TodoStateName, false);
        VisualStateManager.GoToState(this, ViewModel.StaminaStateName, false);

        // 左下角信息卡和右下角开始游戏依次上浮
        MotionHelper.PlayCardEnter(InfoStrip, TimeSpan.Zero);
        MotionHelper.PlayCardEnter(StartButton, Motion.CardStagger);
        MotionHelper.PlayCardEnter(StartGlow, Motion.CardStagger);
        CreateGlow();
    }

    // ===== 开始游戏下方的柔光 =====

    private void CreateGlow()
    {
        if (_glow is not null)
        {
            return;
        }

        var compositor = ElementCompositionPreview.GetElementVisual(StartGlowHost).Compositor;
        _glow = compositor.CreateDropShadow();
        _glow.BlurRadius = 16;
        _glow.Offset = new Vector3(0, 5, 0);
        _glow.Mask = StartGlowShape.GetAlphaMask();

        var visual = compositor.CreateSpriteVisual();
        var margin = StartGlowShape.Margin;
        visual.Size = new Vector2((float)(StartGlow.Width - margin.Left - margin.Right), (float)(StartGlow.Height - margin.Top - margin.Bottom));
        visual.Offset = new Vector3((float)margin.Left, (float)margin.Top, 0);
        visual.Shadow = _glow;
        ElementCompositionPreview.SetElementChildVisual(StartGlowHost, visual);

        StartGlowShape.RegisterPropertyChangedCallback(Shape.FillProperty, (_, _) => WatchGlowBrush());
        WatchGlowBrush();
    }

    // 柔光颜色取自 XiyinAccentGlowBrush：换主题色时跟着渐变，切换深浅主题时换画刷
    private void WatchGlowBrush()
    {
        _glowBrush?.UnregisterPropertyChangedCallback(SolidColorBrush.ColorProperty, _glowToken);
        _glowBrush = StartGlowShape.Fill as SolidColorBrush;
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
            var c = _glowBrush.Color;
            _glow.Color = Microsoft.UI.ColorHelper.FromArgb(0x99, c.R, c.G, c.B);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        TodoFlyout.Hide();
        TodoToast.Hide();
        ViewModel.Deactivate();
    }


    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HomeViewModel.GameStateName))
        {
            VisualStateManager.GoToState(this, ViewModel.GameStateName, true);
        }
        else if (e.PropertyName == nameof(HomeViewModel.ResourceButtonStateName))
        {
            VisualStateManager.GoToState(this, ViewModel.ResourceButtonStateName, true);
        }
        else if (e.PropertyName == nameof(HomeViewModel.TodoStateName))
        {
            VisualStateManager.GoToState(this, ViewModel.TodoStateName, true);
        }
        else if (e.PropertyName == nameof(HomeViewModel.StaminaStateName))
        {
            VisualStateManager.GoToState(this, ViewModel.StaminaStateName, true);
        }
    }

    // ===== 视频壁纸暂停按钮 =====

    private void SetPointerInVideoStrip(bool inside)
    {
        _isPointerInVideoStrip = inside;
        UpdateVideoStrip();
    }

    // 鼠标在底部正中，或用键盘选中按钮时显示；用鼠标点过之后留下的焦点不算，否则移开了还在
    private void UpdateVideoStrip() =>
        VideoStrip.Opacity = _isPointerInVideoStrip || VideoButton.FocusState == FocusState.Keyboard ? 1 : 0;

    // ===== 按钮 =====

    private void PlayTime_Click(object sender, RoutedEventArgs e) => AppNavigation.Go(AppPage.PlayTime);

    private void Resource_Click(object sender, RoutedEventArgs e) => AppNavigation.Go(AppPage.Resource);

    private void AccountInfo_Click(object sender, RoutedEventArgs e) => AppNavigation.Go(AppPage.AccountInfo);

    // 有预下载时两个按钮并成一组，相接的一侧圆角小
    public CornerRadius StartCorners(bool paired) => paired ? new CornerRadius(5, 15, 15, 5) : new CornerRadius(15);

    // 四个字以内时文字右边放得下星球
    public bool HasRoomForPlanet(string text) => text.Length <= 4;

    public Visibility AnyVisible(bool first, bool second) => first || second ? Visibility.Visible : Visibility.Collapsed;

    public double DimWhen(bool dimmed) => Dimming.When(dimmed);

    // 按钮变淡时会透出后面的形状，柔光整个隐藏
    public double GlowWhen(bool dimmed) => dimmed ? 0 : 1;

    private void BrowseScreenshots_Click(object sender, RoutedEventArgs e) => AppNavigation.Go(AppPage.Screenshot);
}