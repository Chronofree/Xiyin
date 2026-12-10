using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Xiyin.Core.Screenshot;
using Xiyin.Services;
using Xiyin.Themes;

namespace Xiyin.Features.Screenshot;

public sealed partial class ScreenshotTileView : UserControl
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
        nameof(Item), typeof(ScreenshotTile), typeof(ScreenshotTileView), new PropertyMetadata(null, OnItemChanged));

    private readonly ThumbnailService _thumbnails = App.Services.GetRequiredService<ThumbnailService>();

    private CancellationTokenSource? _cancel;
    private int _version;
    private int _decodedWidth;

    public ScreenshotTileView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += OnSizeChanged;

        if (!MotionHelper.AnimationsEnabled)
        {
            HoverLayer.OpacityTransition = null;
        }
    }

    public ScreenshotTile? Item
    {
        get => (ScreenshotTile?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    public ImageSource? CurrentImage => ThumbBrush.ImageSource;

    public UIElement AnimationTarget => ImageHost;

    public void FocusTile() => TileButton.Focus(FocusState.Programmatic);

    private static void OnItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((ScreenshotTileView)d).Reload();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ThumbBrush.ImageSource is null && Item is not null)
        {
            Reload();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _cancel?.Cancel();
        _version++;
        ThumbBrush.ImageSource = null;
        _decodedWidth = 0;
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_decodedWidth > 0 && TargetWidth() > _decodedWidth * 1.2)
        {
            Reload();
        }
    }

    private void Reload()
    {
        _cancel?.Cancel();
        var version = ++_version;
        ThumbBrush.ImageSource = null;
        _decodedWidth = 0;
        FailedPanel.Visibility = Visibility.Collapsed;
        HoverLayer.Opacity = 0;
        TimeLabel.Text = Item?.TimeText ?? "";
        AutomationProperties.SetName(TileButton, Item?.AutomationName ?? "");

        if (Item is not { } tile || !IsLoaded)
        {
            return;
        }

        var cancel = new CancellationTokenSource();
        _cancel = cancel;
        _ = LoadAsync(tile, version, cancel.Token);
    }

    private async Task LoadAsync(ScreenshotTile tile, int version, CancellationToken token)
    {
        string? path;
        try
        {
            path = await _thumbnails.GetAsync(tile.Item, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (version != _version)
        {
            return;
        }

        var width = TargetWidth();
        var bitmap = path is null ? null : await ScreenshotImages.LoadFileAsync(path, width);
        if (version != _version)
        {
            return;
        }

        if (bitmap is null)
        {
            FailedPanel.Visibility = Visibility.Visible;
            return;
        }

        ThumbBrush.ImageSource = bitmap;
        _decodedWidth = width;
    }

    private int TargetWidth()
    {
        var scale = XamlRoot?.RasterizationScale ?? 1.0;
        var width = ActualWidth > 0 ? ActualWidth : 240;
        return (int)Math.Ceiling(Math.Min(width * scale, ThumbnailCache.Width));
    }

    private void TileButton_Click(object sender, RoutedEventArgs e)
    {
        DependencyObject? node = this;
        while (node is not null and not ScreenshotPage)
        {
            node = VisualTreeHelper.GetParent(node);
        }

        (node as ScreenshotPage)?.OpenFromTile(this);
    }

    private void TileButton_PointerEntered(object sender, PointerRoutedEventArgs e) => HoverLayer.Opacity = 1;

    private void TileButton_PointerExited(object sender, PointerRoutedEventArgs e) => HoverLayer.Opacity = 0;
}