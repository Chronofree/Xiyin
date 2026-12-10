using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.ViewManagement;
using Xiyin.Core.Theming;
using Xiyin.Themes;

namespace Xiyin.Services;

public sealed class ThemeService(IAppearanceSettings settings)
{
    // Default 是深色，Light 是浅色
    private const string DarkKey = "Default";
    private const string LightKey = "Light";
    private static readonly string[] Themes = [DarkKey, LightKey];

    private static readonly RgbColor Black = new(0, 0, 0);

    private static readonly UISettings UiSettings = new();

    private readonly Dictionary<(string Theme, string Key), Color[]> _originalColors = [];

    // ===== 颜色渐变用的状态 =====
    private readonly Dictionary<DependencyObject, (Color From, Color To)> _transitions = [];
    private readonly Stopwatch _transitionClock = new();
    private bool _isRendering;
    private bool _animateThisPass;
    private int _applyVersion;
    public Func<Action, Task>? ThemeTransition { get; set; }
    private Window? _window;
    private FrameworkElement? _root;

    /// <summary>当前正在使用的外观设置</summary>
    public AppearanceOptions Current { get; private set; } = new();

    public RgbColor? WallpaperAccent { get; private set; }

    public event EventHandler<AppearanceOptions>? Applied;

    public void Attach(Window window)
    {
        _window = window;
        _root = window.Content as FrameworkElement
            ?? throw new InvalidOperationException("窗口内容必须是一个 FrameworkElement（例如 Grid）。");

        _root.ActualThemeChanged += OnRootActualThemeChanged;

        // 壁纸加载出来之前垫在下面
        _window.SystemBackdrop = new MicaBackdrop();

        Apply(settings.Get(), animate: false);
    }

    private void OnRootActualThemeChanged(FrameworkElement sender, object args) => UpdateCaptionButtons();

    public void Update(AppearanceOptions options)
    {
        if (options == Current)
        {
            return;
        }

        settings.Save(options);

        var version = ++_applyVersion;

        var kind = AppearanceTransition.Choose(Current, options, SystemIsDark());
        var transition = kind == AppearanceTransitionKind.ThemeSnapshot ? ThemeTransition : null;

        Debug.WriteLine($"[汐音·主题] 过渡方式 {kind}");

        if (transition is not null && MotionHelper.AnimationsEnabled)
        {
            Current = options;

            _ = transition(() =>
            {
                if (version == _applyVersion)
                {
                    Apply(options, animate: true);
                }
            });
            return;
        }

        Apply(options, animate: true);
    }

    private static bool SystemIsDark() =>
        UiSettings.GetColorValue(UIColorType.Background).R < 128;

    public void SetWallpaperAccent(RgbColor? color)
    {
        if (color == WallpaperAccent)
        {
            return;
        }

        WallpaperAccent = color;

        if (_window is not null && _root is not null)
        {
            ApplyColors(Current, animate: true);
        }
    }

    private void Apply(AppearanceOptions options, bool animate)
    {
        Current = options;
        if (_window is null || _root is null)
        {
            return;
        }

        _root.RequestedTheme = options.Theme switch
        {
            ThemeMode.Light => ElementTheme.Light,
            ThemeMode.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };

        ApplyColors(options, animate);
        UpdateCaptionButtons();
        Applied?.Invoke(this, options);
    }

    // ===== 主题色和字体颜色 =====

    private void ApplyColors(AppearanceOptions options, bool animate)
    {
        BeginColorPass(animate && MotionHelper.AnimationsEnabled);

        ApplyTextColors(DarkKey, options.TextColorDark);
        ApplyTextColors(LightKey, options.TextColorLight);

        var xiyinCount = 0;
        var systemCount = 0;
        foreach (var theme in Themes)
        {
            var accent = AccentResolver.Resolve(
                options.AccentColor,
                WallpaperAccent,
                dark: theme == DarkKey);

            var (xiyin, system) = ApplyAccent(theme, accent);
            xiyinCount += xiyin + ApplySurfaces(theme, accent);
            systemCount += system;
        }

        StartColorTransitions();

        // 调试输出：在 Visual Studio 用 F5 运行时，“输出”窗口里能看到
        Debug.WriteLine(
            $"[汐音·主题] 汐音强调色画刷 {xiyinCount} 个，Windows 控件强调色画刷 {systemCount} 个；" +
            $"壁纸提取色 {WallpaperAccent?.ToHex() ?? "无"}；渐变 {_transitions.Count} 个画刷");
    }

    private void ApplyTextColors(string theme, RgbColor? text)
    {
        SetBrushColor(theme, "XiyinTextPrimaryBrush", ToColor(text));
        SetBrushColor(theme, "XiyinTextSecondaryBrush", ToColor(text, 0xC7));
        SetBrushColor(theme, "XiyinTextTertiaryBrush", ToColor(text, 0x9E));
    }

    private (int Xiyin, int System) ApplyAccent(string theme, RgbColor accent)
    {
        var on = ColorMath.ChooseTextOn(accent);
        Color fill = ToColor(accent);
        Color linkText = ToColor(theme == DarkKey
            ? ColorMath.Mix(accent, ColorMath.White, 0.3)
            : ColorMath.Mix(accent, Black, 0.3));
        Color onAccent = ToColor(on);
        Color onAccentSecondary = ToColor(on, 0xB3);

        var gradient = AccentGradient.For(accent);

        var xiyin = 0;
        xiyin += SetBrushColor(theme, "XiyinAccentBrush", fill);
        xiyin += SetBrushColor(theme, "XiyinOnAccentBrush", onAccent);
        xiyin += SetGradientColors(theme, "XiyinAccentGradientBrush", ToColor(gradient.Start), ToColor(gradient.End));
        xiyin += SetBrushColor(theme, "XiyinAccentGlowBrush", ToColor(gradient.Glow));

        var system = 0;
        system += SetBrushColor(theme, "AccentFillColorDefaultBrush", fill);
        system += SetBrushColor(theme, "AccentFillColorSecondaryBrush", fill);
        system += SetBrushColor(theme, "AccentFillColorTertiaryBrush", fill);
        system += SetBrushColor(theme, "AccentFillColorSelectedTextBackgroundBrush", fill);
        system += SetBrushColor(theme, "AccentTextFillColorPrimaryBrush", linkText);
        system += SetBrushColor(theme, "AccentTextFillColorSecondaryBrush", linkText);
        system += SetBrushColor(theme, "AccentTextFillColorTertiaryBrush", linkText);
        system += SetBrushColor(theme, "TextOnAccentFillColorPrimaryBrush", onAccent);
        system += SetBrushColor(theme, "TextOnAccentFillColorSecondaryBrush", onAccentSecondary);
        system += SetBrushColor(theme, "TextOnAccentFillColorSelectedTextBrush", onAccent);

        return (xiyin, system);
    }

    // 浮层和菜单的底色：跟主题色同一色相，只染一点
    private int ApplySurfaces(string theme, RgbColor accent)
    {
        var dark = theme == DarkKey;
        var surfaces = SurfacePalette.For(accent, dark);

        return SetBrushColor(theme, "XiyinFloatingBrush", ToColor(surfaces.Floating, dark ? (byte)0xF0 : (byte)0xF5))
            + SetBrushColor(theme, "XiyinMenuBrush", ToColor(surfaces.Menu, dark ? (byte)0xF5 : (byte)0xFA));
    }

    // 渐变画刷：设置第一个和最后一个色标
    private int SetGradientColors(string theme, string key, Color start, Color end)
    {
        var brushes = FindBrushes<LinearGradientBrush>(theme, key);
        foreach (var brush in brushes.Where(b => b.GradientStops.Count >= 2))
        {
            SetColor(brush.GradientStops[0], start);
            SetColor(brush.GradientStops[^1], end);
        }

        return brushes.Count;
    }

    private int SetBrushColor(string theme, string key, Color? custom)
    {
        var brushes = FindBrushes<SolidColorBrush>(theme, key);
        if (brushes.Count == 0)
        {
            return 0;
        }

        if (!_originalColors.TryGetValue((theme, key), out var originals))
        {
            originals = brushes.Select(b => b.Color).ToArray();
            _originalColors[(theme, key)] = originals;
        }

        for (var i = 0; i < brushes.Count; i++)
        {
            if (custom is { } color)
            {
                SetColor(brushes[i], color);
            }
            else if (i < originals.Length)
            {
                SetColor(brushes[i], originals[i]);
            }
        }

        return brushes.Count;
    }

    // ===== 颜色渐变 =====

    private void BeginColorPass(bool animate)
    {
        _animateThisPass = animate;

        foreach (var target in _transitions.Keys.ToList())
        {
            _transitions[target] = (ColorOf(target), _transitions[target].To);
        }
    }

    // target：SolidColorBrush 或 GradientStop
    private void SetColor(DependencyObject target, Color color)
    {
        if (!_animateThisPass || ColorOf(target) == color)
        {
            _transitions.Remove(target);
            Paint(target, color);
            return;
        }

        _transitions[target] = (ColorOf(target), color);
    }

    private static Color ColorOf(DependencyObject target) =>
        target is GradientStop stop ? stop.Color : ((SolidColorBrush)target).Color;

    private static void Paint(DependencyObject target, Color color)
    {
        if (target is GradientStop stop)
        {
            stop.Color = color;
        }
        else
        {
            ((SolidColorBrush)target).Color = color;
        }
    }

    private void StartColorTransitions()
    {
        if (_transitions.Count == 0)
        {
            return;
        }

        _transitionClock.Restart();

        if (!_isRendering)
        {
            CompositionTarget.Rendering += OnRendering;
            _isRendering = true;
        }
    }

    private void OnRendering(object? sender, object e)
    {
        var progress = Math.Min(1.0,
            _transitionClock.Elapsed.TotalMilliseconds / Motion.ColorChange.TotalMilliseconds);

        var eased = 1 - Math.Pow(1 - progress, 3);

        foreach (var (target, (from, to)) in _transitions)
        {
            Paint(target, Lerp(from, to, eased));
        }

        if (progress >= 1)
        {
            _transitions.Clear();
            CompositionTarget.Rendering -= OnRendering;
            _isRendering = false;
        }
    }

    private static Color Lerp(Color from, Color to, double t) =>
        ColorHelper.FromArgb(Lerp(from.A, to.A, t), Lerp(from.R, to.R, t), Lerp(from.G, to.G, t), Lerp(from.B, to.B, t));

    private static byte Lerp(byte from, byte to, double t) =>
        (byte)Math.Clamp(Math.Round(from + (to - from) * t), 0, 255);

    // ===== 查找画刷 =====

    private static List<T> FindBrushes<T>(string theme, string key) where T : Brush
    {
        var found = new List<T>();
        Collect(Application.Current.Resources, theme, key, found);
        return found;
    }

    private static void Collect<T>(ResourceDictionary dictionary, string theme, string key, List<T> found) where T : Brush
    {
        if (dictionary.ThemeDictionaries.TryGetValue(theme, out var themed)
            && themed is ResourceDictionary themeDictionary)
        {
            AddIfBrush(themeDictionary, key, found);
            foreach (var inner in themeDictionary.MergedDictionaries)
            {
                AddIfBrush(inner, key, found);
            }
        }

        foreach (var merged in dictionary.MergedDictionaries)
        {
            Collect(merged, theme, key, found);
        }
    }

    private static void AddIfBrush<T>(ResourceDictionary dictionary, string key, List<T> found) where T : Brush
    {
        if (dictionary.TryGetValue(key, out var value) && value is T brush)
        {
            found.Add(brush);
        }
    }

    private static Color ToColor(RgbColor c, byte alpha = 0xFF) =>
        ColorHelper.FromArgb(alpha, c.R, c.G, c.B);

    private static Color? ToColor(RgbColor? color, byte alpha = 0xFF) =>
        color is { } c ? ToColor(c, alpha) : null;

    // ===== 标题栏按钮 =====

    private void UpdateCaptionButtons()
    {
        if (_window is null || _root is null)
        {
            return;
        }

        var titleBar = _window.AppWindow.TitleBar;
        var dark = _root.ActualTheme == ElementTheme.Dark;
        var foreground = dark ? Colors.White : Colors.Black;

        titleBar.ButtonBackgroundColor = Colors.Transparent;
        titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        titleBar.ButtonForegroundColor = foreground;
        titleBar.ButtonHoverForegroundColor = foreground;
        titleBar.ButtonPressedForegroundColor = foreground;
        titleBar.ButtonInactiveForegroundColor = dark
            ? ColorHelper.FromArgb(0x99, 0xFF, 0xFF, 0xFF)
            : ColorHelper.FromArgb(0x99, 0x00, 0x00, 0x00);
        titleBar.ButtonHoverBackgroundColor = dark
            ? ColorHelper.FromArgb(0x15, 0xFF, 0xFF, 0xFF)
            : ColorHelper.FromArgb(0x0F, 0x00, 0x00, 0x00);
        titleBar.ButtonPressedBackgroundColor = dark
            ? ColorHelper.FromArgb(0x0B, 0xFF, 0xFF, 0xFF)
            : ColorHelper.FromArgb(0x09, 0x00, 0x00, 0x00);
    }
}