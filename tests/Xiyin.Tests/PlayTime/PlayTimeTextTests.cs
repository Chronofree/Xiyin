using Xiyin.Core.PlayTime;

namespace Xiyin.Tests.PlayTime;

public sealed class PlayTimeTextTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 20, 0, 0, TimeSpan.FromHours(8));

    private static PlayTimeSummary Summary(DateTimeOffset? last) =>
        new(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, last, false, last is not null);

    [Theory]
    [InlineData(0, "0 分钟")]
    [InlineData(30, "不到 1 分钟")]
    [InlineData(45 * 60, "45 分钟")]
    [InlineData(2 * 3600, "2 小时")]
    [InlineData(2 * 3600 + 15 * 60 + 30, "2 小时 15 分")]
    [InlineData(26 * 3600 + 5 * 60, "26 小时 5 分")]
    public void 时长文字(int seconds, string expected)
    {
        Assert.Equal(expected, PlayTimeText.Duration(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void 没有任何记录_时长显示暂无记录()
    {
        Assert.Equal("暂无记录", PlayTimeText.Duration(Summary(null), TimeSpan.Zero));
        Assert.Equal("0 分钟", PlayTimeText.Duration(Summary(Now.AddDays(-3)), TimeSpan.Zero));
    }

    [Theory]
    [InlineData(0, "0 分钟")]
    [InlineData(30, "不到 1 分钟")]
    [InlineData(45 * 60, "45 分钟")]
    [InlineData(59 * 60 + 59, "59 分钟")]
    [InlineData(3600, "1 小时")]
    [InlineData(3600 + 3 * 60, "1 小时")]
    [InlineData(2 * 3600 + 15 * 60, "2.2 小时")]
    [InlineData(26 * 3600 + 45 * 60, "26.7 小时")]
    [InlineData(99 * 3600 + 59 * 60, "99.9 小时")]
    [InlineData(100 * 3600, "100 小时")]
    [InlineData(126 * 3600 + 45 * 60, "126 小时")]
    public void 简短时长文字_1小时以上按小时保留一位小数(int seconds, string expected)
    {
        Assert.Equal(expected, PlayTimeText.Short(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void 简短时长_没有任何记录_显示暂无记录()
    {
        Assert.Equal("暂无记录", PlayTimeText.Short(Summary(null), TimeSpan.Zero));
    }
}
