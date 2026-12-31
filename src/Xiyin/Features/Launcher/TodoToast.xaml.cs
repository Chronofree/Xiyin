using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Core.Game;
using Xiyin.Core.Home;
using Xiyin.Themes;

namespace Xiyin.Features.Launcher;

// 主页左下角的待办提示：显示 8 秒后淡出
public sealed partial class TodoToast : UserControl
{
    private const string ListGlyph = "\uE9D5";
    private const string ClockGlyph = "\uE823";

    private static readonly TimeSpan DisplayTime = TimeSpan.FromSeconds(8);
    private static readonly Vector3 HiddenOffset = new(0, 6, 0);

    private int _version;
    private HomeNoticeTarget _target;

    public TodoToast()
    {
        InitializeComponent();
        if (!MotionHelper.AnimationsEnabled)
        {
            Card.OpacityTransition = null;
            Card.TranslationTransition = null;
        }
    }

    public event EventHandler<HomeNoticeTarget>? Clicked;

    public async void Show(Notice notice, HomeNoticeTarget target)
    {
        var version = ++_version;
        _target = target;
        Icon.Glyph = target == HomeNoticeTarget.Gacha ? ClockGlyph : ListGlyph;
        TitleText.Text = notice.Title;
        DetailText.Text = notice.Text;
        AutomationProperties.SetName(Card, $"{notice.Title}，{notice.Text}");
        SetVisible(true);

        await Task.Delay(DisplayTime);

        if (version == _version)
        {
            SetVisible(false);
        }
    }

    public void Hide()
    {
        _version++;
        SetVisible(false);
    }

    private void SetVisible(bool visible)
    {
        Card.IsHitTestVisible = visible;
        Card.IsTabStop = visible;
        Card.Opacity = visible ? 1 : 0;
        Card.Translation = visible ? Vector3.Zero : HiddenOffset;
    }

    private void Card_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        Clicked?.Invoke(this, _target);
    }
}
