using Xiyin.Core.Activity;

namespace Xiyin.Tests.Activity;

public sealed class ActivityParserTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.FromHours(8));

    [Fact]
    public void 活动和卡池分开_没有时间的跳过_时间是北京时间()
    {
        var data = ActivityParser.Parse(ActivitySamples.Page, Now)!;

        Assert.Equal("旷野赠礼,昔影寻踪,壳中之梦,终焉矩阵", string.Join(',', data.Events.Select(e => e.Name)));
        Assert.Equal(new DateTimeOffset(2026, 12, 30, 20, 0, 0, TimeSpan.Zero), data.Events[1].StartAt);
        Assert.Equal("沉溺猩红夜色,飞星自春天启航,魇欲", string.Join(',', data.Banners.Select(b => b.Name)));
        Assert.Equal("武器活动唤取", data.Banners[2].Group);
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("<html>")]
    [InlineData("{\"code\":500}")]
    [InlineData("{\"code\":200,\"data\":null}")]
    [InlineData("{\"code\":200,\"data\":{\"contentJson\":{\"sideModules\":[{\"type\":\"quick-entry\"}]}}}")]
    public void 格式不对_返回null(string json) => Assert.Null(ActivityParser.Parse(json, Now));

    [Fact]
    public void 存到本机再读回来_内容相同()
    {
        var data = ActivityParser.Parse(ActivitySamples.Page, Now)!;

        var read = ActivityParser.Read(ActivityParser.Write(data))!;

        Assert.Equal(data.Events, read.Events);
        Assert.Equal(data.Banners, read.Banners);
        Assert.Equal(Now, read.UpdatedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{\"updatedAt\":99999999999999999}")]
    public void 本机的内容坏了_返回null(string json) => Assert.Null(ActivityParser.Read(json));
}
