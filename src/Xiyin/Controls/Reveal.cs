using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Xiyin.Themes;

namespace Xiyin.Controls;

// 提示条出现和消失的动画：用 Reveal.IsOpen 代替 Visibility，元素本身先写 Visibility="Collapsed"。
// 要直接放在 StackPanel 里，下面的内容才会跟着移动；StackPanel 在 Grid 里时，下面几行也跟着移动
public static class Reveal
{
    public static readonly DependencyProperty IsOpenProperty = DependencyProperty.RegisterAttached(
        "IsOpen", typeof(bool), typeof(Reveal), new PropertyMetadata(false, OnIsOpenChanged));

    public static bool GetIsOpen(DependencyObject element) => (bool)element.GetValue(IsOpenProperty);

    public static void SetIsOpen(DependencyObject element, bool value) => element.SetValue(IsOpenProperty, value);

    private static void OnIsOpenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var element = (FrameworkElement)d;
        var open = (bool)e.NewValue;
        if (!element.IsLoaded || !MotionHelper.AnimationsEnabled)
        {
            SetVisible(element, open);
        }
        else if (open)
        {
            Show(element);
        }
        else
        {
            _ = HideAsync(element);
        }
    }

    // 和卡片进场相同，下面的内容同时移开
    private static void Show(FrameworkElement element)
    {
        if (element.Visibility == Visibility.Collapsed)
        {
            element.Visibility = Visibility.Visible;
            element.UpdateLayout();
            MoveFollowing(element, -SpaceOf(element));
        }

        MotionHelper.PlayCardEnter(element, TimeSpan.Zero);
    }

    // 先淡出，再让下面的内容移上来
    private static async Task HideAsync(FrameworkElement element)
    {
        MotionHelper.FadeTo(element, 0f, Motion.Fast);
        await Task.Delay(Motion.Fast);

        // 淡出时又打开了，或已经收起
        if (GetIsOpen(element) || element.Visibility == Visibility.Collapsed)
        {
            return;
        }

        var space = SpaceOf(element);
        SetVisible(element, false);
        MoveFollowing(element, space);
    }

    private static void SetVisible(FrameworkElement element, bool visible)
    {
        element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        MotionHelper.AnimateOpacity(element, 1f, 1f, TimeSpan.Zero);
    }

    // 占的高度，含间距
    private static float SpaceOf(FrameworkElement element) =>
        (float)(element.ActualHeight + (VisualTreeHelper.GetParent(element) is StackPanel panel ? panel.Spacing : 0));

    private static void MoveFollowing(FrameworkElement element, float offset)
    {
        if (VisualTreeHelper.GetParent(element) is not StackPanel panel)
        {
            return;
        }

        for (var i = panel.Children.IndexOf(element) + 1; i < panel.Children.Count; i++)
        {
            if (panel.Children[i].Visibility == Visibility.Visible)
            {
                MotionHelper.PlayMoveFrom(panel.Children[i], offset);
            }
        }

        if (VisualTreeHelper.GetParent(panel) is not Grid grid)
        {
            return;
        }

        foreach (var child in grid.Children.OfType<FrameworkElement>())
        {
            if (Grid.GetRow(child) > Grid.GetRow(panel) && child.Visibility == Visibility.Visible)
            {
                MotionHelper.PlayMoveFrom(child, offset);
            }
        }
    }
}
