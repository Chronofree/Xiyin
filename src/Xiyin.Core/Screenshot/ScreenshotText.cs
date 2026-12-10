using System.Globalization;
using Xiyin.Core.PlayTime;

namespace Xiyin.Core.Screenshot;

public static class ScreenshotText
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static DateOnly LocalDay(ScreenshotItem item, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(item.TakenAt, zone).DateTime);

    public static string DayTitle(DateOnly day, DateOnly today) => (today.DayNumber - day.DayNumber) switch
    {
        0 => "今天",
        1 => "昨天",
        _ when day.Year == today.Year => $"{day.Month}月{day.Day}日 {PlayTimeText.Weekday(day)}",
        _ => $"{day.Year}年{day.Month}月{day.Day}日 {PlayTimeText.Weekday(day)}",
    };

    public static string Summary(IReadOnlyList<ScreenshotItem> items, TimeZoneInfo zone, DateOnly today)
    {
        if (items.Count == 0)
        {
            return "";
        }

        var count = $"共 {items.Count.ToString("N0", Invariant)} 张";
        var newest = LocalDay(items[0], zone);
        var oldest = LocalDay(items[^1], zone);

        if (newest == oldest)
        {
            return $"{count} · {Date(newest, newest.Year != today.Year)}";
        }

        var withYear = oldest.Year != today.Year || newest.Year != today.Year;
        return $"{count} · {Date(oldest, withYear)} – {Date(newest, withYear)}";
    }

    public static string TakenTime(ScreenshotItem item, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(item.TakenAt, zone);
        return $"{local.Year}年{local.Month}月{local.Day}日 {local.ToString("HH:mm", Invariant)}";
    }

    public static string TileTime(ScreenshotItem item, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(item.TakenAt, zone).ToString("HH:mm", Invariant);

    public static string Position(int index, int count) =>
        $"{(index + 1).ToString("N0", Invariant)} / {count.ToString("N0", Invariant)}";

    private static string Date(DateOnly day, bool withYear) =>
        withYear ? $"{day.Year}年{day.Month}月{day.Day}日" : $"{day.Month}月{day.Day}日";
}