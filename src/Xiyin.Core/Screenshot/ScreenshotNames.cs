using System.Globalization;

namespace Xiyin.Core.Screenshot;

public static class ScreenshotNames
{
    public const string TimeFormat = "yyyyMMddHHmmss";

    public static bool TryParseTime(string fileName, out DateTime localTime) =>
        DateTime.TryParseExact(
            Path.GetFileNameWithoutExtension(fileName),
            TimeFormat,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out localTime);
}