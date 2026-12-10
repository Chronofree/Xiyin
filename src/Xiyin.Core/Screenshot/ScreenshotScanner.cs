using Xiyin.Core.Game;

namespace Xiyin.Core.Screenshot;

public enum ScreenshotScanStatus
{
    NoGameDirectory,
    NoFolder,
    Ok,
}

public sealed record ScreenshotScanResult(ScreenshotScanStatus Status, string? Folder, IReadOnlyList<ScreenshotItem> Items)
{
    public static readonly ScreenshotScanResult NoGame =
        new(ScreenshotScanStatus.NoGameDirectory, null, Array.Empty<ScreenshotItem>());
}

public static class ScreenshotFolder
{
    public static string For(string gameDirectory) =>
        Path.Combine(gameDirectory, "Client", "Saved", "ScreenShot");
}

public interface IScreenshotScanner
{
    ScreenshotScanResult Scan();
}

public sealed class ScreenshotScanner(IGameLocator locator, TimeProvider time) : IScreenshotScanner
{
    public ScreenshotScanResult Scan()
    {
        var game = locator.Locate();
        return game is null
            ? ScreenshotScanResult.NoGame
            : ScanFolder(ScreenshotFolder.For(game), time.LocalTimeZone);
    }

    public static ScreenshotScanResult ScanFolder(string folder, TimeZoneInfo zone)
    {
        if (!Directory.Exists(folder))
        {
            return new ScreenshotScanResult(ScreenshotScanStatus.NoFolder, folder, Array.Empty<ScreenshotItem>());
        }

        var items = new List<ScreenshotItem>();
        foreach (var path in Directory.EnumerateFiles(folder))
        {
            if (!ScreenshotFormats.IsImage(path))
            {
                continue;
            }

            try
            {
                var file = new FileInfo(path);
                if (file.Exists)
                {
                    items.Add(Create(file, zone));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // 扫描期间被删除或无权读取
            }
        }

        items.Sort(NewestFirst);
        return new ScreenshotScanResult(ScreenshotScanStatus.Ok, folder, items);
    }

    public static ScreenshotItem Create(FileInfo file, TimeZoneInfo zone)
    {
        var lastWrite = file.LastWriteTimeUtc;
        var takenAt = ScreenshotNames.TryParseTime(file.Name, out var local)
            ? new DateTimeOffset(local, zone.GetUtcOffset(local))
            : new DateTimeOffset(lastWrite, TimeSpan.Zero);

        return new ScreenshotItem(file.FullName, takenAt, file.Length, lastWrite);
    }

    // 时间从新到旧，相同时按文件名倒序
    public static int NewestFirst(ScreenshotItem a, ScreenshotItem b)
    {
        var byTime = b.TakenAt.CompareTo(a.TakenAt);
        return byTime != 0
            ? byTime
            : string.Compare(b.FileName, a.FileName, StringComparison.OrdinalIgnoreCase);
    }
}