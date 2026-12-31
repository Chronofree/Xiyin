using System.Numerics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Xiyin.Controls;
using Xiyin.Core.Gacha;
using Xiyin.Themes;

namespace Xiyin.Features.Gacha;

// 抽卡页的“总览”
public sealed partial class GachaOverviewView : UserControl
{
    private Vector3 _markPosition;
    private Vector2 _markSize;
    private bool _slideMark;
    private bool _keepScroll;

    public GachaOverviewView()
    {
        InitializeComponent();
        ViewModel.DetailShown += (_, _) => PlayChange();

        // 展开、收起或重新显示时，选中底色跟着卡池走
        PoolStrip.LayoutUpdated += (_, _) => PlaceMark();

        Loaded += (_, _) => ApplyLuckColors();
        ActualThemeChanged += (_, _) => ApplyLuckColors();
    }

    public GachaViewModel ViewModel { get; } = App.Services.GetRequiredService<GachaViewModel>();

    // 先左栏后详情卡
    public void PlayEnter()
    {
        MotionHelper.PlayCardEnter(PoolCard, TimeSpan.Zero);
        MotionHelper.PlayCardEnter(DetailCard, Motion.CardStagger);
    }

    // 换卡池：卡片不动，选中底色滑过去，抽数条变到新长度（数字由 RollingText 自己滚动）
    private void PlayChange()
    {
        ApplyLuckColors();

        _slideMark = true;
        PoolCard.UpdateLayout();
        PlaceMark();
        _slideMark = false;

        if (!_keepScroll)
        {
            RowScroller.ChangeView(null, 0, null, disableAnimation: true);
        }

        _keepScroll = false;
        DataBar.PlayAll(FiveStarList);
    }

    // 抽数条按欧气值上色，深浅色主题各一组；不评价的用主题色
    private void ApplyLuckColors()
    {
        var dark = ActualTheme == ElementTheme.Dark;
        foreach (var row in ViewModel.FiveStarRows)
        {
            if (row.Luck is { } luck)
            {
                var color = LuckColors.For(luck, dark);
                row.BarBrush = new SolidColorBrush(ColorHelper.FromArgb(0xFF, color.R, color.G, color.B));
            }
        }
    }

    private void PlaceMark()
    {
        var (strip, index) = FindSelected();
        if (index < 0)
        {
            PoolMark.Visibility = Visibility.Collapsed;
            return;
        }

        if (strip.TryGetElement(index) is not { } card || card.ActualSize.X <= 0)
        {
            return;
        }

        var position = strip.ActualOffset + card.ActualOffset;
        var visible = PoolMark.Visibility == Visibility.Visible;
        if (visible && _markPosition == position && _markSize == card.ActualSize)
        {
            return;
        }

        _markPosition = position;
        _markSize = card.ActualSize;
        PoolMark.Width = _markSize.X;
        PoolMark.Height = _markSize.Y;
        PoolMark.Visibility = Visibility.Visible;
        MotionHelper.SlideTo(PoolMark, _markPosition, Motion.SelectionSlide, animate: visible && _slideMark);
    }

    private (ItemsRepeater Strip, int Index) FindSelected()
    {
        var index = ViewModel.Pools.ToList().FindIndex(p => p.IsSelected);
        return index >= 0
            ? (PoolStrip, index)
            : (BeginnerStrip, ViewModel.BeginnerPools.ToList().FindIndex(p => p.IsSelected));
    }

    // 切换卡池时开关跟着变也会触发这里，值相同就不处理
    private void SkipFirstSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (SkipFirstSwitch.IsOn == ViewModel.SkipFirstFiveStar)
        {
            return;
        }

        // 还是同一个卡池，列表停在原来的位置
        _keepScroll = true;
        ViewModel.SetSkipFirstFiveStar(SkipFirstSwitch.IsOn);
    }
}
