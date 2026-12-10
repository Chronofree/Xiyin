namespace Xiyin.Core.Screenshot;

public sealed record ScreenshotGroup(DateOnly Day, string Title, IReadOnlyList<ScreenshotItem> Items);

public static class ScreenshotGroups
{
    public static IReadOnlyList<ScreenshotGroup> Build(IReadOnlyList<ScreenshotItem> items, TimeZoneInfo zone, DateOnly today)
    {
        var groups = new List<ScreenshotGroup>();
        List<ScreenshotItem>? current = null;
        var currentDay = default(DateOnly);

        foreach (var item in items)
        {
            var day = ScreenshotText.LocalDay(item, zone);
            if (current is null || day != currentDay)
            {
                current = new List<ScreenshotItem>();
                currentDay = day;
                groups.Add(new ScreenshotGroup(day, ScreenshotText.DayTitle(day, today), current));
            }

            current.Add(item);
        }

        return groups;
    }
}