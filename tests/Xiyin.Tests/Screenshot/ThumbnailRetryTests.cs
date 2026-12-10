using Xiyin.Core.Screenshot;

namespace Xiyin.Tests.Screenshot;

public sealed class ThumbnailRetryTests
{
    private static readonly DateTime Written = new(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void 刚写出的文件_重试3次()
    {
        var now = new DateTimeOffset(Written).AddSeconds(2);

        Assert.True(ThumbnailRetry.ShouldRetry(Written, now, 0));
        Assert.True(ThumbnailRetry.ShouldRetry(Written, now, 2));
        Assert.False(ThumbnailRetry.ShouldRetry(Written, now, 3));
    }

    [Fact]
    public void 写出超过5秒的文件_不重试()
    {
        var now = new DateTimeOffset(Written).AddSeconds(6);

        Assert.False(ThumbnailRetry.ShouldRetry(Written, now, 0));
    }
}