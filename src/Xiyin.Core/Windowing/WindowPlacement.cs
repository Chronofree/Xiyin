using System.Globalization;

namespace Xiyin.Core.Windowing;

public sealed record WindowPlacement(PixelRect Bounds, double Scale, bool Maximized);

public readonly record struct DisplayInfo(PixelRect WorkArea, double Scale);

public static class WindowPlacementText
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string Write(WindowPlacement placement)
    {
        var b = placement.Bounds;
        return string.Join(',',
            b.X.ToString(Invariant),
            b.Y.ToString(Invariant),
            b.Width.ToString(Invariant),
            b.Height.ToString(Invariant),
            placement.Scale.ToString("0.###", Invariant),
            placement.Maximized ? "1" : "0");
    }

    public static WindowPlacement? Parse(string? text)
    {
        var parts = text?.Split(',');
        if (parts is not { Length: 6 }
            || !int.TryParse(parts[0], NumberStyles.Integer, Invariant, out var x)
            || !int.TryParse(parts[1], NumberStyles.Integer, Invariant, out var y)
            || !int.TryParse(parts[2], NumberStyles.Integer, Invariant, out var width)
            || !int.TryParse(parts[3], NumberStyles.Integer, Invariant, out var height)
            || !double.TryParse(parts[4], NumberStyles.Float, Invariant, out var scale)
            || width <= 0 || height <= 0 || scale <= 0
            || parts[5] is not ("0" or "1"))
        {
            return null;
        }

        return new WindowPlacement(new PixelRect(x, y, width, height), scale, parts[5] == "1");
    }
}