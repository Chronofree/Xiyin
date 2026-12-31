using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Xiyin.Services;
using Xiyin.Themes;

namespace Xiyin;

// 主窗口：换壁纸、切换深浅主题时的过渡
public sealed partial class MainWindow
{
    private int _imageVersion;

    // 已读好、等着和深浅主题一起换上的壁纸
    private (string Path, BitmapImage Image)? _imageToSwap;

    private async void OnWallpaperImageChanged(object? sender, WallpaperImage e)
    {
        var version = ++_imageVersion;
        _imageToSwap = null;

        if (e is { Path: { } path, Colors: { } colors })
        {
            // 会连带切换深浅：先读好新图，等设置页的底块滑到位，再和主题一起换，只淡出一次
            if (_themeService.WillSwitchTheme(colors))
            {
                var loading = Wallpaper.LoadAsync(path);
                await Task.WhenAll(loading, Task.Delay(Motion.SegmentSlide));
                if (version != _imageVersion || _released)
                {
                    return;
                }

                if (await loading is { } image)
                {
                    _imageToSwap = (path, image);
                }
            }

            var prepared = _imageToSwap is not null;
            _themeService.SetWallpaper(colors);
            if (prepared && _imageToSwap is null)
            {
                return; // 由 PlayThemeTransitionAsync 换上
            }

            _imageToSwap = null;
        }

        await Wallpaper.ShowAsync(e.Path);
    }

    private async Task PlayThemeTransitionAsync(Action swapTheme)
    {
        var next = _imageToSwap;
        var version = _imageVersion;
        _imageToSwap = null;

        void Swap()
        {
            swapTheme();
            if (next is { } wallpaper && version == _imageVersion)
            {
                Wallpaper.ShowAtOnce(wallpaper.Path, wallpaper.Image);
            }
        }

        Wallpaper.HideVideoForSnapshot();
        RootGrid.UpdateLayout();

        var snapshot = new RenderTargetBitmap();
        try
        {
            await snapshot.RenderAsync(RootGrid);
        }
        catch (Exception)
        {
            Swap();
            Wallpaper.RestoreVideoAfterSnapshot();
            return;
        }

        ThemeSnapshot.OpacityTransition = null;
        ThemeSnapshot.Source = snapshot;
        ThemeSnapshot.Opacity = 1;
        ThemeSnapshot.Visibility = Visibility.Visible;

        Swap();

        await Task.Delay(30);

        ThemeSnapshot.OpacityTransition = new ScalarTransition { Duration = Motion.ThemeChange };
        ThemeSnapshot.Opacity = 0;
        await Task.Delay(Motion.ThemeChange);

        if (ThemeSnapshot.Opacity == 0)
        {
            ThemeSnapshot.Visibility = Visibility.Collapsed;
            ThemeSnapshot.Source = null;
        }

        Wallpaper.RestoreVideoAfterSnapshot();
    }
}
