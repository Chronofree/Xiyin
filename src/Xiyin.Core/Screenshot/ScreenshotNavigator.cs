namespace Xiyin.Core.Screenshot;

public static class ScreenshotNavigator
{
    public static int IndexOf(IReadOnlyList<ScreenshotItem> items, string path)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i].FilePath, path, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    public static ScreenshotItem? Neighbor(IReadOnlyList<ScreenshotItem> items, string currentPath, int step)
    {
        var index = IndexOf(items, currentPath);
        if (index < 0)
        {
            return null;
        }

        var target = index + step;
        return target >= 0 && target < items.Count ? items[target] : null;
    }
}