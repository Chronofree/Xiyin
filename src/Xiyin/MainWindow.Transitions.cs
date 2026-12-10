using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Xiyin.Themes;

namespace Xiyin;

// 主窗口：切换深浅主题时的过渡
public sealed partial class MainWindow
{
    private async Task PlayThemeTransitionAsync(Action swap)
    {
        Wallpaper.HideVideoForSnapshot();
        RootGrid.UpdateLayout();

        var snapshot = new RenderTargetBitmap();
        try
        {
            await snapshot.RenderAsync(RootGrid);
        }
        catch (Exception)
        {
            swap();
            Wallpaper.RestoreVideoAfterSnapshot();
            return;
        }

        ThemeSnapshot.OpacityTransition = null;
        ThemeSnapshot.Source = snapshot;
        ThemeSnapshot.Opacity = 1;
        ThemeSnapshot.Visibility = Visibility.Visible;

        swap();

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
