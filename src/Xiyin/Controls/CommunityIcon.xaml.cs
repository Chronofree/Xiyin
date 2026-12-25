using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Xiyin.Core.Community;

namespace Xiyin.Controls;

// 按地址显示官方图标：图片由 CommunityImageCache 下载和缓存；大小用 Width、Height 指定
public sealed partial class CommunityIcon : UserControl
{
    public static readonly DependencyProperty UrlProperty = DependencyProperty.Register(
        nameof(Url), typeof(string), typeof(CommunityIcon),
        new PropertyMetadata(null, (d, _) => ((CommunityIcon)d).Reload()));

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(CommunityIcon),
        new PropertyMetadata("", (d, e) => ((CommunityIcon)d).Fallback.Glyph = (string)e.NewValue));

    public static readonly DependencyProperty GlyphSizeProperty = DependencyProperty.Register(
        nameof(GlyphSize), typeof(double), typeof(CommunityIcon),
        new PropertyMetadata(16d, (d, e) => ((CommunityIcon)d).Fallback.FontSize = (double)e.NewValue));

    private readonly CommunityImageCache _images = App.Services.GetRequiredService<CommunityImageCache>();
    private int _version;

    public CommunityIcon()
    {
        InitializeComponent();
        Fallback.FontSize = GlyphSize;
    }

    public string? Url
    {
        get => (string?)GetValue(UrlProperty);
        set => SetValue(UrlProperty, value);
    }

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public double GlyphSize
    {
        get => (double)GetValue(GlyphSizeProperty);
        set => SetValue(GlyphSizeProperty, value);
    }

    private void Reload() => _ = LoadAsync();

    private async Task LoadAsync()
    {
        var version = ++_version;
        Picture.Source = null;
        Fallback.Visibility = Visibility.Visible;
        if (Url is not { Length: > 0 } url)
        {
            return;
        }

        var path = await _images.GetAsync(url);
        if (path is null || version != _version)
        {
            return;
        }

        var image = new BitmapImage { DecodePixelType = DecodePixelType.Logical };
        if (!double.IsNaN(Width))
        {
            image.DecodePixelWidth = (int)Math.Ceiling(Width);
        }

        image.UriSource = new Uri(path);
        Picture.Source = image;
        Fallback.Visibility = Visibility.Collapsed;
    }

    private void Picture_ImageFailed(object sender, ExceptionRoutedEventArgs e) => Fallback.Visibility = Visibility.Visible;
}
