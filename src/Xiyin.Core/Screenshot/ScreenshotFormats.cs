namespace Xiyin.Core.Screenshot;

public static class ScreenshotFormats
{
    public static readonly string[] Extensions = [".png", ".jpg", ".jpeg", ".bmp", ".webp"];

    public static bool IsImage(string? path) =>
        !string.IsNullOrWhiteSpace(path)
        && Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
}