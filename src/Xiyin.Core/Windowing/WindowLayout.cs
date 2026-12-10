namespace Xiyin.Core.Windowing;

public readonly record struct PixelRect(int X, int Y, int Width, int Height);

public readonly record struct WindowFrame(int Width, int Height, int Caption)
{
    public int ContentExtraHeight => Height - Width >= Caption / 2 ? Caption : 0;

    public (int Width, int Height) OuterFor(int contentWidth, int contentHeight) =>
        (contentWidth + Width, contentHeight - ContentExtraHeight + Height);
}

public static class WindowLayout
{
    public const int DefaultWidth = 1280;
    public const int DefaultHeight = 720;
    public const int MinWidth = 1100;
    public const int MinHeight = 620;
    public const int CaptionHeight = 32;

    public static int ToPixels(double effective, double scale) => (int)Math.Round(effective * scale);

    public static (int Width, int Height) DefaultSize(double scale, WindowFrame frame, PixelRect workArea) =>
        Fit(frame.OuterFor(ToPixels(DefaultWidth, scale), ToPixels(DefaultHeight, scale)), workArea);

    public static (int Width, int Height) MinimumSize(double scale, WindowFrame frame, PixelRect workArea) =>
        Fit(frame.OuterFor(ToPixels(MinWidth, scale), ToPixels(MinHeight, scale)), workArea);

    public static (int X, int Y) CenterIn(int width, int height, PixelRect workArea) =>
        (workArea.X + Math.Max(0, (workArea.Width - width) / 2),
         workArea.Y + Math.Max(0, (workArea.Height - height) / 2));

    public static PixelRect? Restore(WindowPlacement saved, IReadOnlyList<DisplayInfo> displays, WindowFrame frame)
    {
        if (FindDisplay(saved.Bounds, displays) is not { } display)
        {
            return null;
        }

        var area = display.WorkArea;
        var ratio = display.Scale / saved.Scale;
        var (minWidth, minHeight) = MinimumSize(display.Scale, frame, area);

        var width = Math.Clamp((int)Math.Round(saved.Bounds.Width * ratio), minWidth, area.Width);
        var height = Math.Clamp((int)Math.Round(saved.Bounds.Height * ratio), minHeight, area.Height);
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

    private static (int Width, int Height) Fit((int Width, int Height) size, PixelRect workArea) =>
        (Math.Min(size.Width, workArea.Width), Math.Min(size.Height, workArea.Height));
}