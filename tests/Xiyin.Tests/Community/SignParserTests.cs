using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class SignParserTests
{
    [Fact]
    public void 签到状态_读出是否已签_天数_奖励按天排序()
    {
        const string json = """
            {"code":200,"msg":"请求成功","success":true,"data":{
              "isSigIn":false,"sigInNum":19,"omissionNnm":1,"nowServerTimes":"2026-11-20 14:29:07",
              "signInGoodsConfigs":[
                {"goodsId":3,"goodsName":"星声","goodsNum":20,"goodsUrl":"u3","serialNum":2},
                {"goodsId":43010002,"goodsName":"中级共鸣促剂","goodsNum":2,"goodsUrl":"u1","serialNum":0}]}}
            """;

        var status = CommunityParser.ParseSignStatus(json).Value!;

        Assert.False(status.SignedToday);
        Assert.Equal(19, status.SignedDays);
        Assert.Equal(1, status.MissedDays);
        Assert.Equal(
            new[] { new SignReward(1, "中级共鸣促剂", 2, "u1"), new SignReward(3, "星声", 20, "u3") },
            status.Rewards.ToArray());
    }

    [Fact]
    public void 签到状态_缺少是否已签_InvalidResponse()
    {
        Assert.Equal(CommunityApiStatus.InvalidResponse,
            CommunityParser.ParseSignStatus("""{"code":200,"data":{"sigInNum":1}}""").Status);
    }

    [Fact]
    public void 签到状态_登录失效()
    {
        Assert.Equal(CommunityApiStatus.LoginExpired,
            CommunityParser.ParseSignStatus("""{"code":220,"msg":"请重新登录"}""").Status);
    }

    [Fact]
    public void 签到记录_时间按服务器时区_字段齐全()
    {
        const string json = """
            {"code":200,"data":[
              {"goodsId":"36000002","goodsName":"中级密音筒","goodsNum":2,"goodsUrl":"g","orderCode":"1500000000000000001",
               "sendState":true,"sendStateV2":1,"sigInDate":"2026-11-20 01:03:42","type":0},
              {"goodsName":"星声","goodsNum":40,"orderCode":"1","sigInDate":"2026-10-08 23:17:41","type":3}]}
            """;

        var records = CommunityParser.ParseSignRecords(json).Value!;

        Assert.Equal(2, records.Count);
        var first = records[0];
        Assert.Equal("1500000000000000001", first.OrderCode);
        Assert.Equal("36000002", first.GoodsId);
        Assert.Equal(2, first.Count);
        Assert.Equal(new DateTimeOffset(2026, 11, 20, 1, 3, 42, TimeSpan.FromHours(8)), first.Time);
        Assert.Equal(3, records[1].Type);
        Assert.Equal("", records[1].GoodsId);
    }

    [Theory]
    [InlineData("""{"code":200,"data":[]}""", 0)]
    [InlineData("""{"code":200,"data":null}""", 0)]
    public void 签到记录_空(string json, int count)
    {
        Assert.Equal(count, CommunityParser.ParseSignRecords(json).Value!.Count);
    }

    [Theory]
    [InlineData("""{"code":200,"data":[{"goodsName":"a","sigInDate":"2026-11-20 01:03:42"}]}""")]
    [InlineData("""{"code":200,"data":[{"orderCode":"1","goodsName":"a","sigInDate":"2026/11/20"}]}""")]
    [InlineData("""{"code":200,"data":{}}""")]
    public void 签到记录_格式不对_InvalidResponse(string json)
    {
        Assert.Equal(CommunityApiStatus.InvalidResponse, CommunityParser.ParseSignRecords(json).Status);
    }

    [Fact]
    public void 签到_成功()
    {
        var result = CommunityParser.ParseSignIn("""{"code":200,"msg":"请求成功","data":{}}""");

        Assert.Equal(SignInOutcome.Signed, result.Value);
    }

    [Fact]
    public void 签到_重复签到_算已签()
    {
        var result = CommunityParser.ParseSignIn("""{"code":1511,"msg":"请勿重复签到"}""");

        Assert.True(result.IsSuccess);
        Assert.Equal(SignInOutcome.AlreadySigned, result.Value);
    }

    [Fact]
    public void 签到_失败()
    {
        Assert.Equal(CommunityApiStatus.LoginExpired, CommunityParser.ParseSignIn("""{"code":220,"msg":"x"}""").Status);
        Assert.Equal(CommunityApiStatus.ServerError, CommunityParser.ParseSignIn("""{"code":500,"msg":"系统繁忙"}""").Status);
        Assert.Equal(CommunityApiStatus.InvalidResponse, CommunityParser.ParseSignIn("oops").Status);
    }
}
