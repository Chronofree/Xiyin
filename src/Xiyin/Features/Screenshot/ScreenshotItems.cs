using Xiyin.Core.Screenshot;

namespace Xiyin.Features.Screenshot;

public sealed class ScreenshotTile(ScreenshotItem item, string timeText)
{
    public ScreenshotItem Item { get; } = item;

    public string TimeText { get; } = timeText;

    public string AutomationName => $"截图 {TimeText}";
}

public sealed class ScreenshotGroupItem(string title, IReadOnlyList<ScreenshotTile> tiles)
{
    public string Title { get; } = title;

    public IReadOnlyList<ScreenshotTile> Tiles { get; } = tiles;
}