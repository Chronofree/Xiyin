namespace Xiyin.Core.Common;

// 联网失败后隔多久再试：2、5、10 分钟，之后不再自动重试
public static class RetryDelays
{
    private static readonly TimeSpan[] Delays = [TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10)];

    // failures：已经连续失败的次数；不再重试时返回 null
    public static TimeSpan? After(int failures) =>
        failures >= 1 && failures <= Delays.Length ? Delays[failures - 1] : null;
}
