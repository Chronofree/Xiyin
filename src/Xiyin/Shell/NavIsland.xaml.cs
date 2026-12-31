using System.Numerics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Xiyin.Controls;
using Xiyin.Core.Resource;
using Xiyin.Services;
using Xiyin.Themes;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;
using PointerDeviceType = Microsoft.UI.Input.PointerDeviceType;
using RoundedRectangleGeometry = Microsoft.UI.Composition.CompositionRoundedRectangleGeometry;

namespace Xiyin.Shell;

// 顶部灵动岛导航：和标题栏同一行，平时只显示当前页面，鼠标移上去展开成一行页面和资源任务进度
public sealed partial class NavIsland : UserControl
{
    private const float ShellWidth = 760;
    private const float ShellHeight = 44;
    private const float FullHeight = 40;
    private const float FullRadius = 15;
    private const float FallbackFullWidth = 503;
    private const float FullStartScale = 0.96f;
    private const float PillHeight = 30;
    private const float PillTop = 5;
    private const float PillRadius = 12;
    private const float MinPillWidth = 92;

    private readonly List<NavItem> _items = [];
    private readonly DispatcherQueueTimer _closeTimer;
    private readonly RoundedRectangleGeometry _shape;
    private ResourceTaskMonitor? _resources;
    private AppPage? _selected;
    private bool _isOpen;

    private sealed record NavItem(Button Button, StackPanel Label, FrameworkElement Mark);

    public event EventHandler<AppPage>? ItemInvoked;

    public event EventHandler? HitAreaChanged;

    // 当前能点的范围，主窗口据此在标题栏的拖动区域里留出一块
    public Rect HitArea
    {
        get
        {
            var (size, offset) = ShapeFor(_isOpen);
            return new Rect(offset.X, offset.Y, size.X, size.Y);
        }
    }

    public NavIsland()
    {
        InitializeComponent();

        _closeTimer = DispatcherQueue.CreateTimer();
        _closeTimer.Interval = Motion.IslandCloseDelay;
        _closeTimer.IsRepeating = false;
        _closeTimer.Tick += (_, _) => Close();

        foreach (var page in AppPages.All)
        {
            var item = CreateItem(page);
            _items.Add(item);
            if (page.Page == AppPage.Setting)
            {
                ItemsPanel.Children.Add(new DiamondDivider());
            }

            ItemsPanel.Children.Add(item.Button);
        }

        var shell = ElementCompositionPreview.GetElementVisual(Shell);
        _shape = shell.Compositor.CreateRoundedRectangleGeometry();
        shell.Clip = shell.Compositor.CreateGeometricClip(_shape);
        ElementCompositionPreview.GetElementVisual(Full).Opacity = 0f;
        ElementCompositionPreview.GetElementVisual(PlateShadow).Opacity = 0f;
        Morph(open: false, animate: false);

        Pill.Click += (_, _) => Toggle();
        Pill.PointerEntered += OnPillPointerEntered;
        Pill.PointerExited += OnPointerExited;
        Shell.PointerEntered += (_, _) => _closeTimer.Stop();
        Shell.PointerExited += OnPointerExited;
        TaskRow.Click += (_, _) => Invoke(AppPage.Resource);
        TaskRow.LostFocus += (_, _) => CloseIfFocusLeft();
        Mini.SizeChanged += (_, _) => OnMiniSizeChanged();
        Full.SizeChanged += (_, _) =>
        {
            if (_isOpen)
            {
                Morph(open: true, animate: true);
                HitAreaChanged?.Invoke(this, EventArgs.Empty);
            }
        };

        KeyDown += OnKeyDown;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public void Select(AppPage page)
    {
        _selected = page;
        var info = AppPages.Get(page);
        var index = IndexOf(page);

        MiniIcon.Glyph = info.Glyph;
        MiniName.Text = info.NavName;
        AutomationProperties.SetName(Pill, $"导航，当前：{info.Name}");

        for (var i = 0; i < _items.Count; i++)
        {
            _items[i].Mark.Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
            foreach (var child in _items[i].Label.Children.Cast<FrameworkElement>())
            {
                if (i == index)
                {
                    child.SetBinding(ForegroundOf(child), new Binding { Source = AccentSource, Path = new PropertyPath("Fill") });
                }
                else
                {
                    child.ClearValue(ForegroundOf(child));
                }
            }
        }

        // 当前页面的图标弹一下
        if (IsLoaded)
        {
            MotionHelper.PlayPop(MiniIcon, Motion.IslandIconPopScale);
        }
    }

    private static DependencyProperty ForegroundOf(FrameworkElement element) =>
        element is TextBlock ? TextBlock.ForegroundProperty : IconElement.ForegroundProperty;

    private static int IndexOf(AppPage page) => AppPages.All.ToList().FindIndex(p => p.Page == page);

    private NavItem CreateItem(AppPageInfo page)
    {
        var label = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new FontIcon { Glyph = page.Glyph, FontSize = 15 },
                new TextBlock { Text = page.NavName, FontSize = 13, Margin = new Thickness(0, -1, 0, 1), VerticalAlignment = VerticalAlignment.Center },
            },
        };
        var mark = (FrameworkElement)((DataTemplate)Resources["CurrentMarkTemplate"]).LoadContent();
        mark.Visibility = Visibility.Collapsed;

        var item = new Button
        {
            Tag = page.Page,
            Style = (Style)Resources["IslandItemStyle"],
            Content = new Grid { Children = { mark, label } },
        };
        AutomationProperties.SetName(item, page.Name);
        if (page.ShortName is not null)
        {
            ToolTipService.SetToolTip(item, page.Name);
        }

        item.Click += (_, _) => Invoke(page.Page);
        item.LostFocus += (_, _) => CloseIfFocusLeft();
        return new NavItem(item, label, mark);
    }

    private void Invoke(AppPage page)
    {
        Close();
        ItemInvoked?.Invoke(this, page);
    }

    // ===== 展开与收回 =====

    private void Toggle()
    {
        if (_isOpen)
        {
            Close();
            return;
        }

        var byKeyboard = Pill.FocusState == FocusState.Keyboard;
        Open();
        if (byKeyboard)
        {
            var index = _selected is { } selected ? IndexOf(selected) : 0;
            _items[Math.Max(index, 0)].Button.Focus(FocusState.Keyboard);
        }
    }

    private void Open()
    {
        _closeTimer.Stop();
        if (_isOpen)
        {
            return;
        }

        _isOpen = true;
        Shell.IsHitTestVisible = true;
        Pill.IsHitTestVisible = false;
        SetTabStops(true);

        HitAreaChanged?.Invoke(this, EventArgs.Empty);

        Morph(open: true, animate: true);
        MotionHelper.FadeTo(PlateShadow, 1f, Motion.IslandContentIn);
        MotionHelper.FadeTo(Mini, 0f, Motion.IslandContentOut);
        MotionHelper.FadeTo(Full, 1f, Motion.IslandContentIn, Motion.IslandContentDelay);
        if (MotionHelper.AnimationsEnabled)
        {
            var full = ElementCompositionPreview.GetElementVisual(Full);
            full.CenterPoint = FullCenter();
            full.Scale = new Vector3(FullStartScale, FullStartScale, 1);
        }

        MotionHelper.SpringScale(Full, FullCenter(), 1f, Motion.IslandDamping);
    }

    private void Close()
    {
        _closeTimer.Stop();
        if (!_isOpen)
        {
            return;
        }

        _isOpen = false;
        Shell.IsHitTestVisible = false;
        Pill.IsHitTestVisible = true;
        SetTabStops(false);
        HitAreaChanged?.Invoke(this, EventArgs.Empty);

        Morph(open: false, animate: true);
        MotionHelper.FadeTo(PlateShadow, 0f, Motion.IslandContentOut);
        MotionHelper.FadeTo(Full, 0f, Motion.IslandContentOut);
        MotionHelper.SpringScale(Full, FullCenter(), FullStartScale, Motion.IslandDampingSoft);
        MotionHelper.FadeTo(Mini, 1f, Motion.IslandContentIn, Motion.IslandContentDelay);
    }

    private void SetTabStops(bool value)
    {
        foreach (var item in _items)
        {
            item.Button.IsTabStop = value;
        }

        TaskRow.IsTabStop = value;
    }

    private Vector3 FullCenter() => new(FullWidth() / 2, FullHeight / 2, 0);

    private float FullWidth() => Full.ActualWidth > 0 ? (float)Full.ActualWidth : FallbackFullWidth;

    private (Vector2 Size, Vector2 Offset) ShapeFor(bool open)
    {
        var size = open ? new Vector2(FullWidth(), FullHeight) : new Vector2(CollapsedWidth(), PillHeight);
        return (size, new Vector2((ShellWidth - size.X) / 2, open ? 0 : PillTop));
    }

    // 底板在收起和展开之间变形：圆角矩形的大小、位置、圆角一起用弹簧过渡
    private void Morph(bool open, bool animate)
    {
        var (size, offset) = ShapeFor(open);
        var radius = new Vector2(open ? FullRadius : PillRadius);

        if (!animate || !MotionHelper.AnimationsEnabled)
        {
            foreach (var property in new[] { "Size", "Offset", "CornerRadius" })
            {
                _shape.StopAnimation(property);
            }

            _shape.Size = size;
            _shape.Offset = offset;
            _shape.CornerRadius = radius;
            return;
        }

        var damping = open ? Motion.IslandDamping : Motion.IslandDampingSoft;
        SpringShape("Size", size, damping);
        SpringShape("Offset", offset, damping);
        SpringShape("CornerRadius", radius, damping);
    }

    private void SpringShape(string property, Vector2 to, float damping)
    {
        var spring = _shape.Compositor.CreateSpringVector2Animation();
        spring.FinalValue = to;
        spring.DampingRatio = damping;
        spring.Period = Motion.IslandSpringPeriod;
        _shape.StartAnimation(property, spring);
    }

    private float CollapsedWidth() => Math.Max(MinPillWidth, (float)Mini.ActualWidth);

    // 页面名称长短、有无资源任务时宽度不同
    private void OnMiniSizeChanged()
    {
        Pill.Width = CollapsedWidth();
        if (!_isOpen)
        {
            Morph(open: false, animate: IsLoaded);
            HitAreaChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // 触摸时靠点击展开，不响应进入
    private void OnPillPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType != PointerDeviceType.Touch)
        {
            Open();
        }
    }

    // 移出后稍等再收回，鼠标划过边缘不会立刻关掉
    private void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (_isOpen && e.Pointer.PointerDeviceType != PointerDeviceType.Touch)
        {
            _closeTimer.Start();
        }
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape && _isOpen)
        {
            Close();
            Pill.Focus(FocusState.Keyboard);
            e.Handled = true;
        }
    }

    // 键盘焦点离开导航时收回
    private void CloseIfFocusLeft() => DispatcherQueue.TryEnqueue(() =>
    {
        if (_isOpen && XamlRoot is not null && !IsWithin(FocusManager.GetFocusedElement(XamlRoot) as DependencyObject))
        {
            Close();
        }
    });

    private bool IsWithin(DependencyObject? element)
    {
        for (var current = element; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current == this)
            {
                return true;
            }
        }

        return false;
    }

    // ===== 资源任务进度 =====

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_selected is { } page)
        {
            Select(page);
        }

        _resources ??= App.Services.GetRequiredService<ResourceTaskMonitor>();
        _resources.Changed += OnResourcesChanged;
        UpdateTask();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _closeTimer.Stop();
        if (_resources is not null)
        {
            _resources.Changed -= OnResourcesChanged;
        }
    }

    private void OnResourcesChanged(object? sender, EventArgs e) => UpdateTask();

    private void UpdateTask()
    {
        var task = _resources?.Current;
        var visibility = task is null ? Visibility.Collapsed : Visibility.Visible;
        MiniProgress.Visibility = visibility;
        TaskRow.Visibility = visibility;
        if (task is null)
        {
            return;
        }

        var fraction = Math.Clamp(task.Transfer.Fraction, 0, 1);
        foreach (var ring in new[] { MiniRing, FullRing })
        {
            ring.Status = task.Status;
            ring.Fraction = fraction;
        }

        var percent = task.Status switch
        {
            ResourceTaskStatus.Failed => "失败",
            ResourceTaskStatus.Paused => "暂停",
            _ => task.Transfer.TotalBytes > 0 ? $"{ResourceText.Percent(task.Transfer)}%" : "准备",
        };

        MiniPercent.Text = percent;
        FullPercent.Text = percent;

        var line = ResourceText.HomeLine(task);
        TaskTip.Content = line;
        AutomationProperties.SetName(TaskRow, line);
    }
}
