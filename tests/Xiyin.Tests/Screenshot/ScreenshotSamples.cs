using Xiyin.Core.Screenshot;

namespace Xiyin.Tests.Screenshot;

public static class ScreenshotSamples
{
    public static readonly TimeSpan China = TimeSpan.FromHours(8);

    public static readonly TimeZoneInfo Zone =
        TimeZoneInfo.CreateCustomTimeZone("UTC+8", China, "UTC+8", "UTC+8");

    public static readonly DateOnly Today = new(2026, 11, 19);

    public static ScreenshotItem Item(string path, DateTimeOffset takenAt, long length = 100) =>
        new(path, takenAt, length, takenAt.UtcDateTime);

    public static ScreenshotItem At(int year, int month, int day, int hour, int minute) =>
        Item($@"E:\Game\Client\Saved\ScreenShot\{year:0000}{month:00}{day:00}{hour:00}{minute:00}00.png",
            new DateTimeOffset(year, month, day, hour, minute, 0, China));
}