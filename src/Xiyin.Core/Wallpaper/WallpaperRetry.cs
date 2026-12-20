namespace Xiyin.Core.Wallpaper;

// 读取官方壁纸失败后隔多久再试：2、5、10 分钟，之后等下次启动
public static class WallpaperRetry
{
    private static readonly TimeSpan[] Delays = [TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10)];

    // failures：已经连续失败的次数；不再重试时返回 null
    public static TimeSpan? DelayAfter(int failures) =>
        failures >= 1 && failures <= Delays.Length ? Delays[failures - 1] : null;
}