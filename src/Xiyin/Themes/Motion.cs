using System.Numerics;

namespace Xiyin.Themes;

/// <summary>动效参数，对应设计稿“动效”一节</summary>
public static class Motion
{
    // 时长三档：快（小元素淡入淡出、滑动）、标准（列表、截图、颜色）、慢（壁纸等大面积变化）；
    // 新动画先从这三档里选，弹簧和按钮按下不归档
    public static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(150);
    public static readonly TimeSpan Standard = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan Slow = TimeSpan.FromMilliseconds(400);

    public static readonly TimeSpan Press = TimeSpan.FromMilliseconds(100);      // 按钮按下：要即时，不归档
    public static readonly TimeSpan ViewerOpen = Standard;   // 截图打开 / 关闭大图
    public static readonly TimeSpan ViewerSwap = Fast;       // 截图翻页
    public static readonly TimeSpan ItemEnter = Standard;    // 列表进场
    public static readonly TimeSpan Stagger = TimeSpan.FromMilliseconds(30);     // 列表每项间隔
    public static readonly TimeSpan Wallpaper = Slow;        // 壁纸交叉淡化、模糊层
    public static readonly TimeSpan ColorChange = Standard;  // 主题色、字体颜色渐变
    public static readonly TimeSpan ThemeChange = Standard;  // 切换深浅主题：截图淡出
    public static readonly TimeSpan SegmentSlide = Fast;     // 分段选择：底块滑到新选项
    public static readonly TimeSpan SegmentFade = Fast;      // 分段选择：没有选项可滑时底块淡入淡出
    public static readonly TimeSpan WeekBandSlide = Standard; // 时长页柱状图：周底色滑到另一周
    public static readonly TimeSpan SelectionSlide = Standard; // 选中底色滑到另一项：抽卡页的卡池、设置页的分组
    public static readonly TimeSpan NumberRoll = Standard;    // 数字滚动到新值（RollingText）
    public static readonly TimeSpan CheckHold = Standard;     // 待办打勾后停多久再移走
    public static readonly TimeSpan CopiedHold = TimeSpan.FromSeconds(2);        // “已复制”停多久：给人看的，不归档
    public static readonly TimeSpan BarStretch = Slow;        // 条变到新长度（DataBar）
    public const float PageEnterOffset = 12f;     // 列表项、截图翻页的位移
    public const float ButtonPressScale = 0.97f;  // 普通按钮按下

    // 弹簧动画：周期越短越快，阻尼越小回弹越明显
    public static readonly TimeSpan SpringPeriod = TimeSpan.FromMilliseconds(55);
    public const float SpringDamping = 0.62f;       // 带一点回弹，用于弹一下的图标

    // 会动的图标（MotionIcon）
    public static readonly TimeSpan SpinTurn = TimeSpan.FromSeconds(1);  // 转一圈
    public static readonly TimeSpan RingTurn = TimeSpan.FromSeconds(4); // 光点绕星环一圈：循环动画，不归档
    public const float CheckPopScale = 0.7f;        // 打勾和取消时方框弹一下
    public const float IconPopScale = 0.6f;         // 换图标时从这个大小弹到原大小

    // 页面里的卡片和数字：依次上浮淡入；翻页时内容从翻页方向滑入
    public const float CardEnterOffset = 16f;
    public static readonly TimeSpan CardStagger = TimeSpan.FromMilliseconds(60);
    public static readonly TimeSpan CardFade = Fast;
    public const float CardDamping = 0.75f;
    public const float SlideOffset = 40f;
    public static readonly TimeSpan SlideFade = Fast;

    // 顶部灵动岛
    public static readonly TimeSpan IslandSpringPeriod = TimeSpan.FromMilliseconds(60); // 底板变形的弹簧周期
    public const float IslandDamping = 0.72f;       // 展开，轻微回弹
    public const float IslandDampingSoft = 0.9f;    // 收回，几乎不回弹
    public static readonly TimeSpan IslandCloseDelay = TimeSpan.FromMilliseconds(260);  // 鼠标移出后等多久收回
    public static readonly TimeSpan IslandContentIn = TimeSpan.FromMilliseconds(160);   // 内容淡入
    public static readonly TimeSpan IslandContentOut = TimeSpan.FromMilliseconds(90);   // 内容淡出
    public static readonly TimeSpan IslandContentDelay = TimeSpan.FromMilliseconds(60); // 淡入前等底板先长开
    public const float IslandIconPopScale = 1.15f;  // 切换页面时图标弹一下

    // 三次贝塞尔曲线的两个控制点
    public static readonly Vector2 StandardEase1 = new(0f, 0f);
    public static readonly Vector2 StandardEase2 = new(0f, 1f);
    public static readonly Vector2 HoverEase1 = new(0.2f, 0f);
    public static readonly Vector2 HoverEase2 = new(0f, 1f);
}