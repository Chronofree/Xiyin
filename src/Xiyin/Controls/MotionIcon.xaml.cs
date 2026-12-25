using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Themes;

namespace Xiyin.Controls;

// 进行中时图标怎么动；要加新的动画时在这里加一种
public enum MotionEffect
{
    None,

    // 转圈，停下前转完当前这圈
    Spin,
}

// 会动的图标：IsActive 为 true 时按 Effect 动，离开页面或系统关闭动画效果时不动
public sealed partial class MotionIcon : UserControl
{
    // 离转完只差这么一点时直接停
    private static readonly TimeSpan NearlyDone = TimeSpan.FromMilliseconds(50);

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(MotionIcon), new PropertyMetadata("", OnChanged));

    public static readonly DependencyProperty EffectProperty = DependencyProperty.Register(
        nameof(Effect), typeof(MotionEffect), typeof(MotionIcon), new PropertyMetadata(MotionEffect.None, OnChanged));

    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(MotionIcon), new PropertyMetadata(false, OnChanged));

    public static readonly DependencyProperty PopOnChangeProperty = DependencyProperty.Register(
        nameof(PopOnChange), typeof(bool), typeof(MotionIcon), new PropertyMetadata(false));

    private readonly Stopwatch _spinning = new();
    private State _state;
    private int _version;
    private bool _updateQueued;
    private Action? _settled;

    public MotionIcon()
    {
        InitializeComponent();
        Icon.SizeChanged += (_, _) => MotionHelper.CenterPivot(Icon);
        Loaded += (_, _) => Update();
        Unloaded += (_, _) => Reset();
    }

    private enum State
    {
        Still,
        Spinning,
        Finishing,
    }

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public MotionEffect Effect
    {
        get => (MotionEffect)GetValue(EffectProperty);
        set => SetValue(EffectProperty, value);
    }

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    // 换成另一个图标时弹一下
    public bool PopOnChange
    {
        get => (bool)GetValue(PopOnChangeProperty);
        set => SetValue(PopOnChangeProperty, value);
    }

    // 图标停稳、换好后再执行，让旁边的文字和颜色同时变
    public void WhenSettled(Action action)
    {
        _settled = action;
        QueueUpdate();
    }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((MotionIcon)d).QueueUpdate();

    // 图标和 IsActive 常常一起变，合并成一次处理，和先后顺序无关
    private void QueueUpdate()
    {
        if (!IsLoaded || _updateQueued)
        {
            return;
        }

        _updateQueued = DispatcherQueue.TryEnqueue(() =>
        {
            _updateQueued = false;
            Update();
        });
    }

    private void Update()
    {
        var spin = IsLoaded && IsActive && Effect == MotionEffect.Spin && MotionHelper.AnimationsEnabled;
        if (_state == State.Finishing)
        {
            return;
        }

        if (_state == State.Spinning && !spin)
        {
            FinishTurn();
            return;
        }

        ShowGlyph();
        if (_state == State.Still && spin)
        {
            _state = State.Spinning;
            _spinning.Restart();
            MotionHelper.StartSpin(Icon);
        }
    }

    private void ShowGlyph()
    {
        if (Icon.Glyph != Glyph)
        {
            var isFirst = string.IsNullOrEmpty(Icon.Glyph);
            Icon.Glyph = Glyph;
            if (PopOnChange && !isFirst)
            {
                MotionHelper.PlayPop(Icon, Motion.IconPopScale);
                MotionHelper.AnimateOpacity(Icon, 0f, 1f, Motion.Fast);
            }
        }

        var settled = _settled;
        _settled = null;
        settled?.Invoke();
    }

    private void FinishTurn()
    {
        var turn = Motion.SpinTurn;
        var remaining = turn - TimeSpan.FromTicks(_spinning.Elapsed.Ticks % turn.Ticks);
        if (remaining < NearlyDone)
        {
            StopTurn();
            return;
        }

        _state = State.Finishing;
        var version = _version;
        MotionHelper.FinishSpin(Icon, remaining, () =>
        {
            if (version == _version)
            {
                StopTurn();
            }
        });
    }

    private void StopTurn()
    {
        Reset();
        Update();
    }

    private void Reset()
    {
        _version++;
        if (_state != State.Still)
        {
            _state = State.Still;
            MotionHelper.StopSpin(Icon);
        }
    }
}
