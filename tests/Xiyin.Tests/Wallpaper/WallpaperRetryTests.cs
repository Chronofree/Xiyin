using Xiyin.Core.Wallpaper;

namespace Xiyin.Tests.Wallpaper;

public sealed class WallpaperRetryTests
{
    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 5)]
    [InlineData(3, 10)]
    public void 失败后_间隔逐渐变长(int failures, int minutes)
    {
        Assert.Equal(TimeSpan.FromMinutes(minutes), WallpaperRetry.DelayAfter(failures));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(10)]
    public void 没失败或已试满三次_不再重试(int failures)
    {
        Assert.Null(WallpaperRetry.DelayAfter(failures));
    }
}