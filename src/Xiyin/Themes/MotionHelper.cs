using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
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

    private static CompositionEasingFunction CreateEase(Compositor compositor, bool hover) =>
        compositor.CreateCubicBezierEasingFunction(
            hover ? Motion.HoverEase1 : Motion.StandardEase1,
            hover ? Motion.HoverEase2 : Motion.StandardEase2);
}