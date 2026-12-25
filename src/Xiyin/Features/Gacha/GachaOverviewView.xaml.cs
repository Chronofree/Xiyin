using System.Numerics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Controls;
using Xiyin.Themes;

namespace Xiyin.Features.Gacha;

// 抽卡页的“总览”
public sealed partial class GachaOverviewView : UserControl
{
    private Vector3 _ringPosition;
    private Vector2 _ringSize;
    private bool _slideRing;

    public GachaOverviewView()
    {
        InitializeComponent();
        ViewModel.DetailShown += (_, _) => PlayChange();

        // 窗口宽度变化、重新显示时，选中框跟着小卡走
        PoolStrip.LayoutUpdated += (_, _) => PlaceRing();
    }

    public GachaViewModel ViewModel { get; } = App.Services.GetRequiredService<GachaViewModel>();

    // 先保底条带后详情卡
    public void PlayEnter()
    {
        MotionHelper.PlayCardEnter(PoolArea, TimeSpan.Zero);
        MotionHelper.PlayCardEnter(DetailCard, Motion.CardStagger);
    }

    // 换卡池：卡片不动，选中框滑过去，抽数条变到新长度（数字由 RollingText 自己滚动）
    private void PlayChange()
    {
        _slideRing = true;
        PoolArea.UpdateLayout();
        PlaceRing();
        _slideRing = false;

        DataBar.PlayAll(FiveStarList);
    }

    private void PlaceRing()
    {
        var index = ViewModel.Pools.ToList().FindIndex(p => p.IsSelected);
        if (index < 0)
        {
            PoolRing.Visibility = Visibility.Collapsed;
            return;
        }

        if (PoolStrip.TryGetElement(index) is not { } card || card.ActualSize.X <= 0)
        {
            return;
        }

        var visible = PoolRing.Visibility == Visibility.Visible;
        if (visible && _ringPosition == card.ActualOffset && _ringSize == card.ActualSize)
        {
            return;
        }

        _ringPosition = card.ActualOffset;
        _ringSize = card.ActualSize;
        PoolRing.Width = _ringSize.X;
        PoolRing.Height = _ringSize.Y;
        PoolRing.Visibility = Visibility.Visible;
        MotionHelper.SlideTo(PoolRing, _ringPosition, Motion.SelectionSlide, animate: visible && _slideRing);
    }

    // 切换卡池时开关跟着变也会触发这里，值相同就不处理
    private void SkipFirstSwitch_Toggled(object sender, RoutedEventArgs e) =>
        ViewModel.SetSkipFirstFiveStar(SkipFirstSwitch.IsOn);
}
