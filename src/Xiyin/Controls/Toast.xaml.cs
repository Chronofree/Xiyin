using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Xiyin.Core.Game;
using Xiyin.Shell;
using Xiyin.Themes;

namespace Xiyin.Controls;

// 页面右上角或右下角的小提示：显示几秒后淡出，点击后关闭，可以跳到指定页面
public sealed partial class Toast : UserControl
{
    private static readonly Vector3 HiddenOffset = new(0, 6, 0);

    private int _version;
    private AppPage? _target;

    public Toast()
    {
        InitializeComponent();
        if (!MotionHelper.AnimationsEnabled)
        {
            Card.OpacityTransition = null;
            Card.TranslationTransition = null;
        }
    }

    // target：点击提示后跳到的页面
    public async void Show(Notice notice, AppPage? target = null)
    {
        var version = ++_version;
        _target = target;

        VisualStateManager.GoToState(this, "Notice" + notice.Kind, false);
        ToastTitle.Text = notice.Title;
        ToastText.Text = notice.Text;
        ToastText.Visibility = string.IsNullOrEmpty(notice.Text) ? Visibility.Collapsed : Visibility.Visible;

        Card.IsHitTestVisible = true;
        Card.Opacity = 1;
        Card.Translation = Vector3.Zero;

        await Task.Delay(notice.DisplayTime);

        if (version == _version)
        {
            Hide();
        }
    }

    private void Hide()
    {
        Card.IsHitTestVisible = false;
        Card.Opacity = 0;
        Card.Translation = HiddenOffset;
    }

    private void Card_Tapped(object sender, TappedRoutedEventArgs e)
    {
        var target = _target;
        _target = null;
        _version++;
        Hide();

        if (target is { } page)
        {
            AppNavigation.Go(page);
        }
    }
}
