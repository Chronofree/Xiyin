using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaApiParserTests
{
    [Fact]
    public void 成功_读出全部记录_顺序不变()
    {
        var result = GachaApiParser.Parse(GachaSamples.SuccessJson);

        Assert.Equal(GachaApiStatus.Success, result.Status);
        Assert.Equal(3, result.Items.Count);
        var first = result.Items[0];
        Assert.Equal("1512", first.ItemId);
        Assert.Equal("莉莉", first.Name);
        Assert.Equal("角色", first.ItemType);
        Assert.Equal(5, first.Rank);
        Assert.Equal(1, first.Count);
        Assert.Equal(new DateTimeOffset(2026, 11, 12, 11, 16, 30, TimeSpan.FromHours(8)), first.Time);
        Assert.Equal("远行者长刃·辟路", result.Items[2].Name);
    }

    [Fact]
    public void 没有记录_成功且为空()
    {
        var result = GachaApiParser.Parse("""{"code":0,"message":"success","data":[]}""");

        Assert.Equal(GachaApiStatus.Success, result.Status);
        Assert.Empty(result.Items);
    }

    [Fact]
    public void data是null_当作没有记录()
    {
        Assert.Equal(GachaApiStatus.Success, GachaApiParser.Parse("""{"code":0,"message":"success","data":null}""").Status);
    }

    [Fact]
    public void code不是0_ServerError_带上code和message()
    {
        var result = GachaApiParser.Parse("""{"code":-1,"message":"链接已失效","data":null}""");

        Assert.Equal(GachaApiStatus.ServerError, result.Status);
        Assert.Equal(-1, result.Code);
        Assert.Equal("链接已失效", result.Message);
    }

    [Fact]
    public void resourceId是字符串_也认()
    {
        var result = GachaApiParser.Parse("""
            {"code":0,"data":[{"resourceId":"1512","qualityLevel":5,"resourceType":"角色","name":"莉莉","count":1,"time":"2026-11-12 11:16:30"}]}
            """);

        Assert.Equal("1512", Assert.Single(result.Items).ItemId);
    }

    [Theory]
    [InlineData("不是 JSON")]
    [InlineData("[]")]
    [InlineData("""{"message":"success"}""")]
    [InlineData("""{"code":"0","data":[]}""")]
    [InlineData("""{"code":0,"data":{}}""")]
    public void 结构不对_InvalidResponse(string json)
    {
        Assert.Equal(GachaApiStatus.InvalidResponse, GachaApiParser.Parse(json).Status);
    }

    [Theory]
    [InlineData("""{"resourceId":1512,"qualityLevel":5,"resourceType":"角色","name":"莉莉","count":1}""")]
    [InlineData("""{"resourceId":1512,"qualityLevel":5,"resourceType":"角色","name":"莉莉","count":1,"time":"2026/11/12 11:16:30"}""")]
    [InlineData("""{"resourceId":1512,"resourceType":"角色","name":"莉莉","count":1,"time":"2026-11-12 11:16:30"}""")]
    [InlineData("""{"qualityLevel":5,"resourceType":"角色","name":"莉莉","count":1,"time":"2026-11-12 11:16:30"}""")]
    public void 有一条记录格式不对_整个结果无效(string badItem)
    {
        var json = "{\"code\":0,\"data\":[" + badItem + "]}";

        Assert.Equal(GachaApiStatus.InvalidResponse, GachaApiParser.Parse(json).Status);
    }
}