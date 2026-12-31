using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;
using Xiyin.Core.Todo;
using Xiyin.Shell;
using Xiyin.Themes;

namespace Xiyin.Features.Launcher;

// 信息卡上方弹出的待办列表
public sealed partial class TodoPanel : UserControl
{
    public TodoPanel()
    {
        InitializeComponent();
        Unloaded += (_, _) => StopFold();
    }

    // 由主页在显示之前设置
    public HomeViewModel ViewModel { get; set; } = null!;

    public event EventHandler<AppPage>? PageRequested;

    private void Row_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: TodoRow row })
        {
            PageRequested?.Invoke(this, row.Item.Kind == TodoKind.GachaRecord ? AppPage.Gacha : AppPage.AccountInfo);
        }
    }

    // 方框弹一下，停一会儿再把这一行移到“已完成”或移回来
    private async void Check_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: TodoRow row } box)
        {
            return;
        }

        var done = box.IsChecked == true;
        MotionHelper.PlayPop(box, Motion.CheckPopScale);
        if (!await ViewModel.SetTodoDoneAsync(row, done))
        {
            box.IsChecked = !done;
            return;
        }

        if (MotionHelper.AnimationsEnabled)
        {
            await Task.Delay(Motion.CheckHold);

            // “已完成”收起时没有地方可去，先淡出
            if (done && !ViewModel.IsTodoDoneExpanded && box.Parent is UIElement line)
            {
                MotionHelper.FadeTo(line, 0f, Motion.Fast);
                await Task.Delay(Motion.Fast);
            }
        }

        var before = Positions();
        await ViewModel.RefreshTodosAsync();
        PlayChange(before);
    }

    private void Done_Click(object sender, RoutedEventArgs e)
    {
        var before = Positions();
        ViewModel.IsTodoDoneExpanded = !ViewModel.IsTodoDoneExpanded;
        PlayChange(before);
    }

    // ===== 列表变化时的动画 =====

    // 原来就有的从旧位置移到新位置，新出现的淡入
    private void PlayChange(Dictionary<object, double> before)
    {
        if (!IsLoaded)
        {
            return;
        }

        UpdateLayout();
        foreach (var (key, element) in VisibleParts())
        {
            if (!before.TryGetValue(key, out var from))
            {
                MotionHelper.PlayItemEnter(element, TimeSpan.Zero);
            }
            else if (Math.Abs(from - PositionOf(element)) > 0.5)
            {
                MotionHelper.PlayMoveFrom(element, (float)(from - PositionOf(element)));
            }
        }
    }

    private Dictionary<object, double> Positions()
    {
        var positions = new Dictionary<object, double>();
        foreach (var (key, element) in VisibleParts())
        {
            positions[key] = PositionOf(element);
        }

        return positions;
    }

    // 列表高度变化时底边不动，所以从底边算
    private double PositionOf(UIElement element) =>
        element.TransformToVisual(this).TransformPoint(new Point(0, 0)).Y - ActualHeight;

    // 每一行用待办的标识和截止时间，标题用控件自己；打勾前后标识不变，所以能从待办滑到“已完成”
    private IEnumerable<(object Key, UIElement Element)> VisibleParts()
    {
        foreach (var part in new FrameworkElement[] { TaskList, UpcomingTitle, UpcomingList, BannerTitle, BannerList, DoneTitle, DoneList })
        {
            if (part.Visibility != Visibility.Visible)
            {
                continue;
            }

            if (part is not ItemsControl list)
            {
                yield return (part, part);
                continue;
            }

            for (var i = 0; i < list.Items.Count; i++)
            {
                if (list.Items[i] is TodoRow row && list.ContainerFromIndex(i) is UIElement container)
                {
                    yield return ((row.Item.Section, row.Item.Key, row.Item.EndAt), container);
                }
            }
        }
    }
}
