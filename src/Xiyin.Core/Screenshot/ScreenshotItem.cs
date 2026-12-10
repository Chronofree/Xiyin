namespace Xiyin.Core.Screenshot;

public sealed record ScreenshotItem(string FilePath, DateTimeOffset TakenAt, long Length, DateTime LastWriteUtc)
{
    public string FileName => Path.GetFileName(FilePath);
}