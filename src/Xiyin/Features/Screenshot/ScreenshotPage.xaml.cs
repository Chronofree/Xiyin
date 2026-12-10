using System.ComponentModel;
using System.Numerics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Xiyin.Services;
using Xiyin.Themes;

namespace Xiyin.Features.Screenshot;

public sealed partial class ScreenshotPage : Page
{
    private const int EnterAnimatedGroups = 6;

    private readonly ThumbnailService _thumbnails = App.Services.GetRequiredService<ThumbnailService>();

    private int _viewerVersion;
    private int _viewerDecodedWidth;
    private int _viewerNaturalWidth;
    private long _enterUntil;
    private bool _hasShownContent;
    private bool _closing;

    public ScreenshotViewModel ViewModel { get; } = App.Services.GetRequiredService<ScreenshotViewModel>();

    public ScreenshotPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.NoticeRaised += (_, notice) => Toast.Show(notice);
        ViewModel.ViewerItemRemoved += (_, _) => HideViewer();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.Activate();

        // 第一次显示时由每天的网格依次进场；之后再回到页面，网格整体上浮
        if (_hasShownContent && ViewModel.ContentStateName == "Ready")
        {
            MotionHelper.PlayCardEnter(GroupsRepeater, TimeSpan.Zero);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel.Deactivate();
        _closing = false;
        HideViewer();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ScreenshotViewModel.ContentStateName))
        {
            return;
        }

        if (ViewModel.ContentStateName == "Ready" && !_hasShownContent)
        {
            _hasShownContent = true;
            _enterUntil = Environment.TickCount64 + 1000;
        }

        VisualStateManager.GoToState(this, "Content" + ViewModel.ContentStateName, false);
    }

    private void GroupsRepeater_ElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Index < EnterAnimatedGroups && Environment.TickCount64 < _enterUntil)
        {
            MotionHelper.PlayItemEnter(args.Element, Motion.Stagger * args.Index);
        }
    }


    internal void OpenFromTile(ScreenshotTileView view)
    {
        if (view.Item is not { } tile || ViewModel.IsViewerOpen)
        {
            return;
        }

        var placeholder = view.CurrentImage;

        ViewModel.OpenViewer(tile);
        _viewerDecodedWidth = 0;
        _viewerNaturalWidth = 0;
        ViewerFailed.Visibility = Visibility.Collapsed;
        ViewerImageBack.Source = null;
        ViewerImage.Source = placeholder;
        Viewer.Visibility = Visibility.Visible;
        Viewer.UpdateLayout();

        MotionHelper.AnimateOpacity(ContentScroller, 1f, 0f, Motion.ViewerSwap);
        if (placeholder is not null && view.AnimationTarget is FrameworkElement source)
        {
            GrowFromTile(source);
        }

        BackButton.Focus(FocusState.Programmatic);

        _ = ShowAsync(tile, ++_viewerVersion, placeholder is not null);
    }

    private void CloseViewer()
    {
        if (ViewModel.ViewerTile is not { } tile || _closing)
        {
            return;
        }

        var target = RealizeTile(tile);
        if (!MotionHelper.AnimationsEnabled
            || target?.AnimationTarget is not FrameworkElement destination
            || ViewerImage.Source is null
            || ViewerImage.ActualWidth <= 0)
        {
            HideViewer();
            target?.FocusTile();
            return;
        }

        _ = ShrinkToTileAsync(destination, target);
    }

    // 打开大图：图片从格子的位置放大到大图，和关闭时反过来。
    // 不用连接动画：大图还没显示出来时它会先把格子藏起来，看起来是缩略图先消失
    private void GrowFromTile(FrameworkElement source)
    {
        if (!MotionHelper.AnimationsEnabled || ViewerImage.ActualWidth <= 0 || ViewerImage.ActualHeight <= 0)
        {
            return;
        }

        var to = ViewerImage.TransformToVisual(this).TransformBounds(new Rect(0, 0, ViewerImage.ActualWidth, ViewerImage.ActualHeight));
        var from = source.TransformToVisual(this).TransformBounds(new Rect(0, 0, source.ActualWidth, source.ActualHeight));

        ElementCompositionPreview.SetIsTranslationEnabled(ViewerImage, true);
        var visual = ElementCompositionPreview.GetElementVisual(ViewerImage);
        var compositor = visual.Compositor;
        var ease = compositor.CreateCubicBezierEasingFunction(Motion.StandardEase1, Motion.StandardEase2);
        var startScale = new Vector2((float)(from.Width / to.Width), (float)(from.Height / to.Height));
        visual.CenterPoint = Vector3.Zero;
        visual.Scale = new Vector3(startScale, 1f);
        visual.Properties.InsertVector3("Translation", new Vector3((float)(from.X - to.X), (float)(from.Y - to.Y), 0f));
        var clip = AnimateCorners(visual, new Vector2((float)to.Width, (float)to.Height), new Vector2(TileRadius(source)) / startScale, Vector2.Zero, ease);
        _ = ClearClipAsync(visual, clip);

        var scale = compositor.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(1f, Vector3.One, ease);
        scale.Duration = Motion.ViewerOpen;
        var move = compositor.CreateVector3KeyFrameAnimation();
        move.InsertKeyFrame(1f, Vector3.Zero, ease);
        move.Duration = Motion.ViewerOpen;
        visual.StartAnimation("Scale", scale);
        visual.StartAnimation("Translation", move);
    }

    // 大图的四角跟着缩放在直角和格子的圆角之间渐变；圆角设在缩放前的尺寸上，所以按缩放比例换算
    private static Microsoft.UI.Composition.CompositionClip AnimateCorners(
        Microsoft.UI.Composition.Visual visual,
        Vector2 size,
        Vector2 fromRadius,
        Vector2 toRadius,
        Microsoft.UI.Composition.CompositionEasingFunction ease)
    {
        var compositor = visual.Compositor;
        var geometry = compositor.CreateRoundedRectangleGeometry();
        geometry.Size = size;
        geometry.CornerRadius = fromRadius;
        var clip = compositor.CreateGeometricClip(geometry);
        visual.Clip = clip;

        var corner = compositor.CreateVector2KeyFrameAnimation();
        corner.InsertKeyFrame(1f, toRadius, ease);
        corner.Duration = Motion.ViewerOpen;
        geometry.StartAnimation("CornerRadius", corner);
        return clip;
    }

    // 放大完成后去掉裁剪，之后窗口变大小时不会把图裁掉
    private static async Task ClearClipAsync(Microsoft.UI.Composition.Visual visual, Microsoft.UI.Composition.CompositionClip clip)
    {
        await Task.Delay(Motion.ViewerOpen);
        if (visual.Clip == clip)
        {
            visual.Clip = null;
        }
    }

    private static float TileRadius(FrameworkElement tile) =>
        tile is Border border ? (float)border.CornerRadius.TopLeft : 0f;

    // 关闭大图：图片本身从当前位置缩回格子，不用连接动画（它会先按快照尺寸跳一下）
    private async Task ShrinkToTileAsync(FrameworkElement destination, ScreenshotTileView view)
    {
        _closing = true;
        _viewerVersion++;

        var from = ViewerImage.TransformToVisual(this).TransformBounds(new Rect(0, 0, ViewerImage.ActualWidth, ViewerImage.ActualHeight));
        var to = destination.TransformToVisual(this).TransformBounds(new Rect(0, 0, destination.ActualWidth, destination.ActualHeight));

        // 网格同时淡入，目标格子先藏起来，等大图缩到位再显示，免得两张叠在一起
        destination.Opacity = 0;

        ElementCompositionPreview.SetIsTranslationEnabled(ViewerImage, true);
        var visual = ElementCompositionPreview.GetElementVisual(ViewerImage);
        var compositor = visual.Compositor;
        var ease = compositor.CreateCubicBezierEasingFunction(Motion.StandardEase1, Motion.StandardEase2);
        visual.CenterPoint = Vector3.Zero;
        var endScale = new Vector2((float)(to.Width / from.Width), (float)(to.Height / from.Height));
        AnimateCorners(visual, new Vector2((float)from.Width, (float)from.Height), Vector2.Zero, new Vector2(TileRadius(destination)) / endScale, ease);

        var scale = compositor.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(1f, new Vector3(endScale, 1f), ease);
        scale.Duration = Motion.ViewerOpen;
        var move = compositor.CreateVector3KeyFrameAnimation();
        move.InsertKeyFrame(1f, new Vector3((float)(to.X - from.X), (float)(to.Y - from.Y), 0f), ease);
        move.Duration = Motion.ViewerOpen;
        visual.StartAnimation("Scale", scale);
        visual.StartAnimation("Translation", move);

        foreach (var chrome in new UIElement[] { ViewerToolbar, PreviousButton, NextButton })
        {
            MotionHelper.AnimateOpacity(chrome, 1f, 0f, Motion.ViewerSwap);
        }

        MotionHelper.AnimateOpacity(ContentScroller, 0f, 1f, Motion.ViewerOpen);

        await Task.Delay(Motion.ViewerOpen);

        visual.StopAnimation("Scale");
        visual.StopAnimation("Translation");
        visual.Scale = Vector3.One;
        visual.Properties.InsertVector3("Translation", Vector3.Zero);
        visual.Clip = null;
        destination.Opacity = 1;
        foreach (var chrome in new UIElement[] { ViewerToolbar, PreviousButton, NextButton })
        {
            MotionHelper.AnimateOpacity(chrome, 1f, 1f, TimeSpan.Zero);
        }

        HideViewer(fadeContent: false);
        view.FocusTile();
        _closing = false;
    }

    private void HideViewer(bool fadeContent = true)
    {
        var wasOpen = Viewer.Visibility == Visibility.Visible;
        _viewerVersion++;
        ViewModel.CloseViewer();
        Viewer.Visibility = Visibility.Collapsed;
        ViewerImage.Source = null;
        ViewerImageBack.Source = null;
        ViewerFailed.Visibility = Visibility.Collapsed;
        _viewerDecodedWidth = 0;
        _viewerNaturalWidth = 0;

        if (wasOpen && fadeContent)
        {
            MotionHelper.AnimateOpacity(ContentScroller, 0f, 1f, Motion.ViewerSwap);
        }
    }

    private void Step(int step)
    {
        if (_closing || ViewModel.Step(step) is not { } tile)
        {
            return;
        }

        var version = ++_viewerVersion;
        ViewerImageBack.Source = ViewerImage.Source;
        ViewerImage.Source = null;
        ViewerFailed.Visibility = Visibility.Collapsed;
        _viewerDecodedWidth = 0;
        _viewerNaturalWidth = 0;
        MotionHelper.PlaySwap(ViewerImage, ViewerImageBack, step);

        _ = ClearBackAsync(version);
        _ = ShowAsync(tile, version, hasPlaceholder: false);
    }

    private async Task ShowAsync(ScreenshotTile tile, int version, bool hasPlaceholder)
    {
        if (!hasPlaceholder)
        {
            var thumbPath = _thumbnails.PathFor(tile.Item);
            if (File.Exists(thumbPath)
                && await ScreenshotImages.LoadFileAsync(thumbPath, Core.Screenshot.ThumbnailCache.Width) is { } thumb
                && version == _viewerVersion)
            {
                ViewerImage.Source = thumb;
            }
        }

        await LoadFullAsync(tile, version);
    }

    private async Task LoadFullAsync(ScreenshotTile tile, int version)
    {
        var (width, height) = AreaSize();
        var scale = XamlRoot?.RasterizationScale ?? 1.0;
        var full = await ScreenshotImages.LoadFullAsync(tile.Item.FilePath, width, height, scale);
        if (version != _viewerVersion || !ViewModel.IsViewerOpen)
        {
            return;
        }

        if (full is null)
        {
            ViewerImage.Source = null;
            ViewerFailed.Visibility = Visibility.Visible;
            return;
        }

        ViewerImage.Source = full.Image;
        _viewerDecodedWidth = full.DecodedWidth;
        _viewerNaturalWidth = full.NaturalWidth;
    }

    private async Task ClearBackAsync(int version)
    {
        await Task.Delay(Motion.ViewerSwap + TimeSpan.FromMilliseconds(50));
        if (version == _viewerVersion)
        {
            ViewerImageBack.Source = null;
        }
    }

    private void ViewerArea_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (ViewModel.ViewerTile is not { } tile || _viewerDecodedWidth == 0 || _viewerDecodedWidth >= _viewerNaturalWidth)
        {
            return;
        }

        var target = AreaSize().Width * (XamlRoot?.RasterizationScale ?? 1.0);
        if (target > _viewerDecodedWidth * 1.2)
        {
            _ = LoadFullAsync(tile, ++_viewerVersion);
        }
    }

    private (double Width, double Height) AreaSize() =>
        ViewerArea.ActualWidth > 0
            ? (ViewerArea.ActualWidth, ViewerArea.ActualHeight)
            : (Math.Max(1, ActualWidth - 72), Math.Max(1, ActualHeight - 160));

    private ScreenshotTileView? RealizeTile(ScreenshotTile tile)
    {
        var (group, index) = ViewModel.Locate(tile);
        if (group < 0 || GroupsRepeater.GetOrCreateElement(group) is not FrameworkElement groupElement)
        {
            return null;
        }

        groupElement.UpdateLayout();
        if (FindDescendant<ItemsRepeater>(groupElement) is not { } tiles
            || tiles.GetOrCreateElement(index) is not ScreenshotTileView view)
        {
            return null;
        }

        view.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
        ContentScroller.UpdateLayout();
        return view;
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : class
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                return match;
            }

            if (FindDescendant<T>(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private void Back_Click(object sender, RoutedEventArgs e) => CloseViewer();

    private void Previous_Click(object sender, RoutedEventArgs e) => Step(-1);

    private void Next_Click(object sender, RoutedEventArgs e) => Step(1);

    private void Viewer_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Left:
                Step(-1);
                break;
            case VirtualKey.Right:
                Step(1);
                break;
            case VirtualKey.Escape:
                CloseViewer();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

}