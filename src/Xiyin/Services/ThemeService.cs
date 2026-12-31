using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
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

    public RgbColor? WallpaperAccent => _wallpaper.Accent;

    private WallpaperColors _wallpaper = new();

    // 当前壁纸是亮是暗；还没读出来时是上次的结果
    private bool _wallpaperIsBright;

    public event EventHandler<AppearanceOptions>? Applied;

    public void Attach(Window window)
    {
        _window = window;
        _root = window.Content as FrameworkElement
            ?? throw new InvalidOperationException("窗口内容必须是一个 FrameworkElement（例如 Grid）。");

        _root.ActualThemeChanged += OnRootActualThemeChanged;

        // 壁纸加载出来之前垫在下面
        _window.SystemBackdrop = new MicaBackdrop();

        _wallpaperIsBright = settings.GetWallpaperIsBright();
        Apply(settings.Get(), animate: false);
    }

    private void OnRootActualThemeChanged(FrameworkElement sender, object args) => UpdateCaptionButtons();

    public void Update(AppearanceOptions options)
    {
        if (options == Current)
        {
            return;
        }

        var wasDark = IsDark(Current);
        settings.Save(options);
        ApplyWithTransition(options, wasDark);
    }

    private bool IsDark(AppearanceOptions options) => AppearanceTransition.IsDark(options.Theme, _wallpaperIsBright);

    // 实际深浅变了才用截图过渡；窗口看不见时直接换
    private void ApplyWithTransition(AppearanceOptions options, bool wasDark)
    {
        var version = ++_applyVersion;
        var transition = IsDark(options) != wasDark && _window is { Visible: true } ? ThemeTransition : null;

        if (transition is not null && MotionHelper.AnimationsEnabled)
        {
            Current = options;

            // 颜色直接换到位：截图淡出已经是过渡，再渐变一遍会看到颜色在变
            _ = transition(() =>
            {
                if (version == _applyVersion)
                {
                    Apply(options, animate: false);
                }
            });
            return;
        }

        Apply(options, animate: true);
    }

    /// <summary>换成这张壁纸会不会连带切换深浅</summary>
    public bool WillSwitchTheme(WallpaperColors colors) =>
        colors.IsBright is { } isBright && AppearanceTransition.IsDark(Current.Theme, isBright) != IsDark(Current);

    // 换了壁纸：主题色跟着变；主题是“跟随壁纸”时，明暗变了就切换深浅
    public void SetWallpaper(WallpaperColors colors)
    {
        if (colors == _wallpaper)
        {
            return;
        }

        var wasDark = IsDark(Current);
        _wallpaper = colors;
        if (colors.IsBright is { } isBright && isBright != _wallpaperIsBright)
        {
            _wallpaperIsBright = isBright;
            settings.SaveWallpaperIsBright(isBright);
        }

        if (_window is null || _root is null)
        {
            return;
        }

        if (IsDark(Current) != wasDark)
        {
            ApplyWithTransition(Current, wasDark);
        }
        else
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

        _root.RequestedTheme = IsDark(options) ? ElementTheme.Dark : ElementTheme.Light;

        ApplyColors(options, animate);
        UpdateCaptionButtons();
        Applied?.Invoke(this, options);
    }

    // ===== 主题色和字体颜色 =====

    private void ApplyColors(AppearanceOptions options, bool animate)
    {
        BeginColorPass(animate && MotionHelper.AnimationsEnabled);

        ApplyTextColors(DarkKey, options.TextColorDark, 0xB3);
        ApplyTextColors(LightKey, options.TextColorLight, 0x9E);

        foreach (var theme in Themes)
        {
            var accent = AccentResolver.Resolve(
                options.AccentColor,
                WallpaperAccent,
                dark: theme == DarkKey);

            ApplyAccent(theme, accent);
            ApplySurfaces(theme, accent);
        }

        StartColorTransitions();
    }

    // faintAlpha：最淡一档文字的不透明度，深色主题的背景较亮，要高一些
    private void ApplyTextColors(string theme, RgbColor? text, byte faintAlpha)
    {
        SetBrushColor(theme, "XiyinTextPrimaryBrush", ToColor(text));
        SetBrushColor(theme, "XiyinTextSecondaryBrush", ToColor(text, 0xC7));
        SetBrushColor(theme, "XiyinTextTertiaryBrush", ToColor(text, faintAlpha));
    }

    private void ApplyAccent(string theme, RgbColor accent)
    {
        var on = ColorMath.ChooseTextOn(accent);
        Color fill = ToColor(accent);
        Color linkText = ToColor(theme == DarkKey
            ? ColorMath.Mix(accent, ColorMath.White, 0.3)
            : ColorMath.Mix(accent, Black, 0.3));
        Color onAccent = ToColor(on);
        Color onAccentSecondary = ToColor(on, 0xB3);

        var gradient = AccentGradient.For(accent);

        SetBrushColor(theme, "XiyinAccentBrush", fill);
        SetGradientColors(theme, "XiyinAccentFadeBrush", ToColor(accent, 0), fill);
        SetBrushColor(theme, "XiyinOnAccentBrush", onAccent);
        SetBrushColor(theme, "XiyinRingBrush", ToColor(gradient.Ring));
        SetGradientColors(theme, "XiyinRingFadeBrush", ToColor(gradient.Ring, 0x40), ToColor(gradient.Ring));
        SetGradientColors(theme, "XiyinPlanetBrush", ToColor(gradient.Ring, 0xA6), ToColor(gradient.Ring, 0x40));
        SetGradientColors(theme, "XiyinAccentGradientBrush", ToColor(gradient.Start), ToColor(gradient.End));
        SetBrushColor(theme, "XiyinAccentGlowBrush", ToColor(gradient.Glow));

        SetBrushColor(theme, "AccentFillColorDefaultBrush", fill);
        SetBrushColor(theme, "AccentFillColorSecondaryBrush", fill);
        SetBrushColor(theme, "AccentFillColorTertiaryBrush", fill);
        SetBrushColor(theme, "AccentFillColorSelectedTextBackgroundBrush", fill);
        SetBrushColor(theme, "AccentTextFillColorPrimaryBrush", linkText);
        SetBrushColor(theme, "AccentTextFillColorSecondaryBrush", linkText);
        SetBrushColor(theme, "AccentTextFillColorTertiaryBrush", linkText);
        SetBrushColor(theme, "TextOnAccentFillColorPrimaryBrush", onAccent);
        SetBrushColor(theme, "TextOnAccentFillColorSecondaryBrush", onAccentSecondary);
        SetBrushColor(theme, "TextOnAccentFillColorSelectedTextBrush", onAccent);
    }

    // 底板和菜单的底色：掺壁纸的颜色，没有壁纸时用主题色
    private void ApplySurfaces(string theme, RgbColor accent)
    {
        var dark = theme == DarkKey;
        var color = SurfacePalette.For(WallpaperAccent ?? accent, dark);
        var surface = ToColor(color, dark ? SurfacePalette.DarkAlpha : SurfacePalette.LightAlpha);
        SetGradientColors(theme, "XiyinFloatingBrush", surface, surface);
        SetBrushColor(theme, "XiyinMenuBrush", ToColor(color, dark ? SurfacePalette.DarkMenuAlpha : SurfacePalette.LightMenuAlpha));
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