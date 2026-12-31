namespace Xiyin.Core.Windowing;

public readonly record struct PixelRect(int X, int Y, int Width, int Height);

public readonly record struct WindowFrame(int Width, int Height, int Caption)
{
    public int ContentExtraHeight => Height - Width >= Caption / 2 ? Caption : 0;

    public (int Width, int Height) OuterFor(int contentWidth, int contentHeight) =>
        (contentWidth + Width, contentHeight - ContentExtraHeight + Height);

    public (int Width, int Height) ContentFor(int outerWidth, int outerHeight) =>
        (outerWidth - Width, outerHeight - Height + ContentExtraHeight);
}

// 拖动改大小时按住的边，数值和 Windows 的 WMSZ_* 一致
public enum SizingEdge
{
    Left = 1,
    Right = 2,
    Top = 3,
    TopLeft = 4,
    TopRight = 5,
    Bottom = 6,
    BottomLeft = 7,
    BottomRight = 8,
}

/// <summary>设置里可选的窗口大小；Width 是内容区宽度，高度按 16:9</summary>
public sealed record WindowSizePreset(int Width, string? Note = null)
{
    /// <summary>选项文字，如“1280 × 720（默认）”</summary>
    public string Text
    {
        get
        {
            var size = WindowLayout.SizeText(Width, WindowLayout.ContentHeightFor(Width));
            return Note is null ? size : $"{size}（{Note}）";
        }
    }
}

public static class WindowLayout
{
    public const int DefaultWidth = 1280;
    public const int MinWidth = 1100;
    public const int CaptionHeight = 32;

    // 内容区固定 16:9，窗口只能等比例缩放；最大化时不限
    public const int RatioWidth = 16;
    public const int RatioHeight = 9;

    // 从小到大，第一个是最小尺寸
    public static IReadOnlyList<WindowSizePreset> SizePresets { get; } =
    [
        new(MinWidth, "最小"),
        new(DefaultWidth, "默认"),
        new(1440),
        new(1600),
        new(1920),
    ];

    public static string SizeText(int width, int height) => $"{width} × {height}";

    /// <summary>当前屏幕放得下的窗口大小；最小的一个总是保留</summary>
    public static IReadOnlyList<WindowSizePreset> PresetsFor(double scale, WindowFrame frame, PixelRect workArea)
    {
        var max = MaxContentWidth(frame, workArea);
        return SizePresets.Where((p, i) => i == 0 || ToPixels(p.Width, scale) <= max).ToList();
    }

    /// <summary>当前内容区大小对应第几个，都对不上时为 -1；换算会有 1 像素的误差</summary>
    public static int IndexOfPreset(IReadOnlyList<WindowSizePreset> presets, int contentWidth, int contentHeight)
    {
        for (var i = 0; i < presets.Count; i++)
        {
            var width = presets[i].Width;
            if (Math.Abs(width - contentWidth) <= 1 && Math.Abs(ContentHeightFor(width) - contentHeight) <= 1)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>换成选的大小：中心不动，超出屏幕时往里挪</summary>
    public static PixelRect Resize(WindowSizePreset preset, PixelRect current, double scale, WindowFrame frame, PixelRect workArea)
    {
        var (width, height) = Fit(ToPixels(preset.Width, scale), frame, workArea);
        return CenterOver(width, height, current, workArea);
    }

    public static int ToPixels(double effective, double scale) => (int)Math.Round(effective * scale);

    public static (int Width, int Height) DefaultSize(double scale, WindowFrame frame, PixelRect workArea) =>
        Fit(ToPixels(DefaultWidth, scale), frame, workArea);

    public static (int Width, int Height) MinimumSize(double scale, WindowFrame frame, PixelRect workArea) =>
        Fit(ToPixels(MinWidth, scale), frame, workArea);

    // 内容区宽度对应的 16:9 高度
    public static int ContentHeightFor(int contentWidth) =>
        (int)Math.Round((double)contentWidth * RatioHeight / RatioWidth, MidpointRounding.AwayFromZero);

    // 内容区高度能放下的最大 16:9 宽度
    public static int ContentWidthFor(int contentHeight) =>
        (int)Math.Floor((double)contentHeight * RatioWidth / RatioHeight);

    // 拖动改大小：按住左右边或四个角时按宽度算高度，按住上下边时按高度算宽度；对边不动
    public static PixelRect KeepRatio(PixelRect rect, SizingEdge edge, WindowFrame frame)
    {
        var (contentWidth, contentHeight) = frame.ContentFor(rect.Width, rect.Height);
        if (edge is SizingEdge.Top or SizingEdge.Bottom)
        {
            var (width, _) = frame.OuterFor(ContentWidthFor(contentHeight), contentHeight);
            return rect with { Width = width };
        }

        var (_, height) = frame.OuterFor(contentWidth, ContentHeightFor(contentWidth));
        return edge is SizingEdge.TopLeft or SizingEdge.TopRight
            ? rect with { Y = rect.Y + rect.Height - height, Height = height }
            : rect with { Height = height };
    }

    public static (int X, int Y) CenterIn(int width, int height, PixelRect workArea) =>
        (workArea.X + Math.Max(0, (workArea.Width - width) / 2),
         workArea.Y + Math.Max(0, (workArea.Height - height) / 2));

    // 放在 owner 中间；owner 靠近屏幕边缘时往里挪，放不下时缩到工作区以内
    public static PixelRect CenterOver(int width, int height, PixelRect owner, PixelRect workArea)
    {
        width = Math.Min(width, workArea.Width);
        height = Math.Min(height, workArea.Height);
        var x = Math.Clamp(owner.X + (owner.Width - width) / 2, workArea.X, workArea.X + workArea.Width - width);
        var y = Math.Clamp(owner.Y + (owner.Height - height) / 2, workArea.Y, workArea.Y + workArea.Height - height);
        return new PixelRect(x, y, width, height);
    }

    public static PixelRect? Restore(WindowPlacement saved, IReadOnlyList<DisplayInfo> displays, WindowFrame frame)
    {
        if (FindDisplay(saved.Bounds, displays) is not { } display)
        {
            return null;
        }

        var area = display.WorkArea;
        var ratio = display.Scale / saved.Scale;
        var (minWidth, minHeight) = MinimumSize(display.Scale, frame, area);

        var (savedContent, _) = frame.ContentFor((int)Math.Round(saved.Bounds.Width * ratio), 0);
        var (width, height) = Fit(savedContent, frame, area);
        if (width < minWidth || height < minHeight)
        {
            (width, height) = (minWidth, minHeight);
        }

        var x = Math.Clamp(saved.Bounds.X, area.X, area.X + area.Width - width);
        var y = Math.Clamp(saved.Bounds.Y, area.Y, area.Y + area.Height - height);

        return new PixelRect(x, y, width, height);
    }

    public static DisplayInfo? FindDisplay(PixelRect bounds, IReadOnlyList<DisplayInfo> displays)
    {
        var centerX = bounds.X + bounds.Width / 2;
        var centerY = bounds.Y + bounds.Height / 2;
        foreach (var display in displays)
        {
            var a = display.WorkArea;
            if (centerX >= a.X && centerX < a.X + a.Width && centerY >= a.Y && centerY < a.Y + a.Height)
            {
                return display;
            }
        }

        DisplayInfo? best = null;
        long bestArea = 0;
        foreach (var display in displays)
        {
            var overlap = OverlapArea(bounds, display.WorkArea);
            if (overlap > bestArea)
            {
                bestArea = overlap;
                best = display;
            }
        }

        return best;
    }

    private static long OverlapArea(PixelRect a, PixelRect b)
    {
        long width = Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X);
        long height = Math.Min(a.Y + a.Height, b.Y + b.Height) - Math.Max(a.Y, b.Y);
        return width > 0 && height > 0 ? width * height : 0;
    }

    // 按内容区宽度得到 16:9 的窗口大小；放不下时等比例缩到工作区以内
    private static (int Width, int Height) Fit(int contentWidth, WindowFrame frame, PixelRect workArea)
    {
        var width = Math.Min(contentWidth, MaxContentWidth(frame, workArea));
        return frame.OuterFor(width, ContentHeightFor(width));
    }

    // 工作区里放得下的最大 16:9 内容区宽度
    private static int MaxContentWidth(WindowFrame frame, PixelRect workArea)
    {
        var (maxWidth, maxHeight) = frame.ContentFor(workArea.Width, workArea.Height);
        return Math.Min(maxWidth, ContentWidthFor(maxHeight));
    }
}