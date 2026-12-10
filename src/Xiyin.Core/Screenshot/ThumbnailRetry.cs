namespace Xiyin.Core.Screenshot;

public static class ThumbnailRetry
{
    public const int MaxRetries = 3;
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan RecentWindow = TimeSpan.FromSeconds(5);

    public static bool ShouldRetry(DateTime lastWriteUtc, DateTimeOffset now, int retriesDone) =>
        retriesDone < MaxRetries && now.UtcDateTime - lastWriteUtc <= RecentWindow;
}