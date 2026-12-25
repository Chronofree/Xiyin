using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.UI.ViewManagement;

namespace Xiyin.Themes;

public static class MotionHelper
{
    private static readonly UISettings UiSettings = new();

    public static bool AnimationsEnabled => UiSettings.AnimationsEnabled;

    public static void AnimateScale(UIElement element, float to, TimeSpan duration)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        visual.CenterPoint = new Vector3(element.ActualSize.X / 2, element.ActualSize.Y / 2, 0);
        var target = new Vector3(to, to, 1);

        if (!AnimationsEnabled || duration <= TimeSpan.Zero)
        {
            visual.StopAnimation("Scale");
            visual.Scale = target;
            return;
        }

        var compositor = visual.Compositor;
        var animation = compositor.CreateVector3KeyFrameAnimation();
        animation.InsertKeyFrame(1f, target, CreateEase(compositor, hover: true));
        animation.Duration = duration;
        visual.StartAnimation("Scale", animation);
    }

    // 按下时缩小，松开或移出时恢复
    public static void AddPressFeedback(UIElement element)
    {
        element.AddHandler(
            UIElement.PointerPressedEvent,
            new PointerEventHandler((_, _) => AnimateScale(element, Motion.ButtonPressScale, Motion.Press)),
            handledEventsToo: true);
        element.AddHandler(
            UIElement.PointerReleasedEvent,
            new PointerEventHandler((_, _) => AnimateScale(element, 1f, Motion.Press)),
            handledEventsToo: true);
        element.PointerExited += (_, _) => AnimateScale(element, 1f, Motion.Press);
        element.PointerCaptureLost += (_, _) => AnimateScale(element, 1f, Motion.Press);
    }

    public static void SpringScale(UIElement element, Vector3 center, float to, float damping, TimeSpan delay = default)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        visual.CenterPoint = center;
        var target = new Vector3(to, to, 1);
        if (!AnimationsEnabled)
        {
            visual.StopAnimation("Scale");
            visual.Scale = target;
            return;
        }

        var spring = visual.Compositor.CreateSpringVector3Animation();
        spring.FinalValue = target;
        spring.DampingRatio = damping;
        spring.Period = Motion.SpringPeriod;
        spring.DelayTime = delay;
        visual.StartAnimation("Scale", spring);
    }

    // 图标弹一下：从 from 倍弹回原大小
    public static void PlayPop(FrameworkElement element, float from)
    {
        if (!AnimationsEnabled)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(element);
        var center = new Vector3(element.ActualSize / 2, 0);
        visual.CenterPoint = center;
        visual.Scale = new Vector3(from, from, 1);
        SpringScale(element, center, 1f, Motion.SpringDamping);
    }

    // 缩放、旋转以元素中心为准；元素大小变了要重新调用
    public static void CenterPivot(FrameworkElement element) =>
        ElementCompositionPreview.GetElementVisual(element).CenterPoint = new Vector3(element.ActualSize / 2, 0);

    // 一直转圈，直到 FinishSpin 或 StopSpin
    public static void StartSpin(FrameworkElement element)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        CenterPivot(element);

        var compositor = visual.Compositor;
        var spin = compositor.CreateScalarKeyFrameAnimation();
        spin.InsertKeyFrame(0f, 0f);
        spin.InsertKeyFrame(1f, 360f, compositor.CreateLinearEasingFunction());
        spin.Duration = Motion.SpinTurn;
        spin.IterationBehavior = AnimationIterationBehavior.Forever;
        visual.StartAnimation("RotationAngleInDegrees", spin);
    }

    // 从当前角度转完这一圈
    public static void FinishSpin(FrameworkElement element, TimeSpan remaining, Action finished)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        var rest = compositor.CreateScalarKeyFrameAnimation();
        rest.InsertKeyFrame(1f, 360f, compositor.CreateLinearEasingFunction());
        rest.Duration = remaining;
        visual.StartAnimation("RotationAngleInDegrees", rest);
        batch.Completed += (_, _) => finished();
        batch.End();
    }

    public static void StopSpin(FrameworkElement element)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        visual.StopAnimation("RotationAngleInDegrees");
        visual.RotationAngleInDegrees = 0f;
    }

    // 从当前透明度渐变到目标值
    public static void FadeTo(UIElement element, float to, TimeSpan duration, TimeSpan delay = default)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        if (!AnimationsEnabled)
        {
            visual.StopAnimation("Opacity");
            visual.Opacity = to;
            return;
        }

        var compositor = visual.Compositor;
        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(1f, to, CreateEase(compositor, hover: false));
        fade.Duration = duration;
        fade.DelayTime = delay;
        visual.StartAnimation("Opacity", fade);
    }

    // 卡片进场：先放到下方并隐藏，再弹簧上移、淡入
    public static void PlayCardEnter(UIElement element, TimeSpan delay)
    {
        if (!AnimationsEnabled)
        {
            return;
        }

        PlaySpringFrom(element, new Vector3(0, Motion.CardEnterOffset, 0), delay);
    }

    // 上面的内容出现或消失后，从原来的位置移到新位置
    public static void PlayMoveFrom(UIElement element, float offsetY)
    {
        if (!AnimationsEnabled)
        {
            return;
        }

        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var move = compositor.CreateVector3KeyFrameAnimation();
        move.InsertKeyFrame(0f, new Vector3(0, offsetY, 0));
        move.InsertKeyFrame(1f, Vector3.Zero, CreateEase(compositor, hover: false));
        move.Duration = Motion.Standard;
        visual.StartAnimation("Translation", move);
    }

    // 从当前位置滑到 to；animate 为 false 时直接放过去
    public static void SlideTo(UIElement element, Vector3 to, TimeSpan duration, bool animate)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        if (!animate || !AnimationsEnabled)
        {
            visual.StopAnimation("Translation");
            visual.Properties.InsertVector3("Translation", to);
            return;
        }

        var compositor = visual.Compositor;
        var move = compositor.CreateVector3KeyFrameAnimation();
        move.InsertKeyFrame(1f, to, CreateEase(compositor, hover: false));
        move.Duration = duration;
        visual.StartAnimation("Translation", move);
    }

    // 条从旧长度变到新长度；改的是裁剪形状，圆角不变形
    public static void PlayStretch(CompositionRoundedRectangleGeometry shape, Vector2 from, Vector2 to)
    {
        var compositor = shape.Compositor;
        var stretch = compositor.CreateVector2KeyFrameAnimation();
        stretch.InsertKeyFrame(0f, from);
        stretch.InsertKeyFrame(1f, to, CreateEase(compositor, hover: false));
        stretch.Duration = Motion.BarStretch;
        shape.StartAnimation("Size", stretch);
    }

    // 翻页：direction 为 1 时从右边滑入，-1 时从左边
    public static void PlaySlideIn(UIElement element, int direction)
    {
        if (!AnimationsEnabled || direction == 0)
        {
            return;
        }

        PlaySpringFrom(element, new Vector3(Motion.SlideOffset * Math.Sign(direction), 0, 0), TimeSpan.Zero);
    }

    private static void PlaySpringFrom(UIElement element, Vector3 offset, TimeSpan delay)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;

        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0f);
        fade.InsertKeyFrame(1f, 1f, CreateEase(compositor, hover: false));
        fade.Duration = delay > TimeSpan.Zero ? Motion.CardFade : Motion.SlideFade;
        fade.DelayTime = delay;
        fade.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;

        // 指定起点：上一次还没停稳时也从偏移处开始
        visual.StopAnimation("Translation");
        visual.Properties.InsertVector3("Translation", offset);
        var spring = compositor.CreateSpringVector3Animation();
        spring.InitialValue = offset;
        spring.InitialVelocity = Vector3.Zero;
        spring.FinalValue = Vector3.Zero;
        spring.DampingRatio = Motion.CardDamping;
        spring.Period = Motion.SpringPeriod;
        spring.DelayTime = delay;
        spring.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;

        visual.StartAnimation("Opacity", fade);
        visual.StartAnimation("Translation", spring);
    }

    public static void PlayGrow(FrameworkElement element, TimeSpan delay)
    {
        if (!AnimationsEnabled)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(element);
        element.SizeChanged += (_, e) =>
            visual.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height, 0);

        var compositor = visual.Compositor;
        var grow = compositor.CreateVector3KeyFrameAnimation();
        grow.InsertKeyFrame(0f, new Vector3(1, 0, 1));
        grow.InsertKeyFrame(1f, Vector3.One, CreateEase(compositor, hover: false));
        grow.Duration = Motion.ItemEnter;
        grow.DelayTime = delay;
        grow.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        visual.StartAnimation("Scale", grow);
    }

    public static void AnimateOpacity(UIElement element, float from, float to, TimeSpan duration)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        if (!AnimationsEnabled || duration <= TimeSpan.Zero)
        {
            visual.StopAnimation("Opacity");
            visual.Opacity = to;
            return;
        }

        var compositor = visual.Compositor;
        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, from);
        fade.InsertKeyFrame(1f, to, CreateEase(compositor, hover: false));
        fade.Duration = duration;
        visual.StartAnimation("Opacity", fade);
    }

    public static void PlayItemEnter(UIElement element, TimeSpan delay)
    {
        if (!AnimationsEnabled)
        {
            return;
        }

        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var ease = CreateEase(compositor, hover: false);

        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0f);
        fade.InsertKeyFrame(1f, 1f, ease);
        fade.Duration = Motion.ItemEnter;
        fade.DelayTime = delay;
        fade.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;

        var move = compositor.CreateVector3KeyFrameAnimation();
        move.InsertKeyFrame(0f, new Vector3(0, Motion.PageEnterOffset, 0));
        move.InsertKeyFrame(1f, Vector3.Zero, ease);
        move.Duration = Motion.ItemEnter;
        move.DelayTime = delay;
        move.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;

        visual.StartAnimation("Opacity", fade);
        visual.StartAnimation("Translation", move);
    }

    public static void PlaySwap(UIElement incoming, UIElement outgoing, int direction)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(incoming, true);
        ElementCompositionPreview.SetIsTranslationEnabled(outgoing, true);
        var inVisual = ElementCompositionPreview.GetElementVisual(incoming);
        var outVisual = ElementCompositionPreview.GetElementVisual(outgoing);

        if (!AnimationsEnabled)
        {
            inVisual.StopAnimation("Opacity");
            inVisual.StopAnimation("Translation");
            inVisual.Opacity = 1f;
            inVisual.Properties.InsertVector3("Translation", Vector3.Zero);
            outVisual.StopAnimation("Opacity");
            outVisual.Opacity = 0f;
            return;
        }

        var offset = new Vector3(Motion.PageEnterOffset * Math.Sign(direction), 0, 0);
        var compositor = inVisual.Compositor;
        var ease = CreateEase(compositor, hover: false);

        inVisual.StartAnimation("Opacity", Scalar(compositor, 0f, 1f, ease));
        inVisual.StartAnimation("Translation", Vector(compositor, offset, Vector3.Zero, ease));
        outVisual.StartAnimation("Opacity", Scalar(compositor, 1f, 0f, ease));
        outVisual.StartAnimation("Translation", Vector(compositor, Vector3.Zero, -offset, ease));
    }

    private static ScalarKeyFrameAnimation Scalar(Compositor compositor, float start, float end, CompositionEasingFunction ease)
    {
        var animation = compositor.CreateScalarKeyFrameAnimation();
        animation.InsertKeyFrame(0f, start);
        animation.InsertKeyFrame(1f, end, ease);
        animation.Duration = Motion.ViewerSwap;
        return animation;
    }

    private static Vector3KeyFrameAnimation Vector(Compositor compositor, Vector3 start, Vector3 end, CompositionEasingFunction ease)
    {
        var animation = compositor.CreateVector3KeyFrameAnimation();
        animation.InsertKeyFrame(0f, start);
        animation.InsertKeyFrame(1f, end, ease);
        animation.Duration = Motion.ViewerSwap;
        return animation;
    }

    // 往 Storyboard 里加一段 StandardEase 动画；目标值要先设好，动画结束后停在那里
    public static void AddTo(
        Storyboard storyboard,
        DependencyObject target,
        string property,
        double from,
        double to,
        TimeSpan duration,
        bool dependent)
    {
        var animation = new DoubleAnimationUsingKeyFrames
        {
            FillBehavior = FillBehavior.Stop,
            EnableDependentAnimation = dependent,
        };
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame { KeyTime = TimeSpan.Zero, Value = from });
        animation.KeyFrames.Add(new SplineDoubleKeyFrame
        {
            KeyTime = duration,
            Value = to,
            KeySpline = new KeySpline
            {
                ControlPoint1 = new Windows.Foundation.Point(Motion.StandardEase1.X, Motion.StandardEase1.Y),
                ControlPoint2 = new Windows.Foundation.Point(Motion.StandardEase2.X, Motion.StandardEase2.Y),
            },
        });
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        storyboard.Children.Add(animation);
    }

    private static CompositionEasingFunction CreateEase(Compositor compositor, bool hover) =>
        compositor.CreateCubicBezierEasingFunction(
            hover ? Motion.HoverEase1 : Motion.StandardEase1,
            hover ? Motion.HoverEase2 : Motion.StandardEase2);
}