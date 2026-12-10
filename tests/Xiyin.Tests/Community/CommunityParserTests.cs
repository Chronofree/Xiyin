using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class CommunityParserTests
{
    [Fact]
    public void 角色列表_数字和字符串ID都能读()
    {
        const string json = """
            {"code":200,"msg":"请求成功","success":true,"data":[
              {"userId":12345678,"roleId":"100123456","roleName":"漂泊者","serverId":"s1"},
              {"userId":"12345678","roleId":100654321,"roleName":"第二个"}]}
            """;

        var result = CommunityParser.ParseRoles(json);

        Assert.Equal(CommunityApiStatus.Success, result.Status);
        Assert.Equal(
            new[] { new CommunityRole("12345678", "100123456", "漂泊者"), new CommunityRole("12345678", "100654321", "第二个") },
            result.Value!.ToArray());
    }

    [Fact]
    public void 角色列表_没有绑定角色_成功但为空()
    {
        Assert.Empty(CommunityParser.ParseRoles("""{"code":200,"msg":"请求成功","data":[]}""").Value!);
        Assert.Empty(CommunityParser.ParseRoles("""{"code":200,"msg":"请求成功","data":null}""").Value!);
    }

    [Fact]
    public void 角色列表_缺少ID_InvalidResponse()
    {
        var result = CommunityParser.ParseRoles("""{"code":200,"data":[{"userId":1,"roleName":"x"}]}""");

        Assert.Equal(CommunityApiStatus.InvalidResponse, result.Status);
    }

    [Theory]
    [InlineData("""{"code":220,"msg":"请重新登录"}""")]
    [InlineData("""{"code":500,"msg":"登录已过期，请重新登录"}""")]
    [InlineData("""{"code":403,"msg":"Token 无效"}""")]
    public void 登录失效_LoginExpired(string json)
    {
        Assert.Equal(CommunityApiStatus.LoginExpired, CommunityParser.ParseRoles(json).Status);
    }

    [Fact]
    public void 其他错误码_ServerError_保留code和msg()
    {
        var result = CommunityParser.ParseRoles("""{"code":1005,"msg":"系统繁忙"}""");

        Assert.Equal(CommunityApiStatus.ServerError, result.Status);
        Assert.Equal(1005, result.Code);
        Assert.Equal("系统繁忙", result.Message);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"msg":"没有code"}""")]
    [InlineData("""{"code":"200"}""")]
    public void 格式不对_InvalidResponse(string json)
    {
        Assert.Equal(CommunityApiStatus.InvalidResponse, CommunityParser.ParseRoles(json).Status);
    }

    [Fact]
    public void 访问令牌_data是JSON字符串()
    {
        var result = CommunityParser.ParseAccessToken(
            """{"code":200,"msg":"请求成功","data":"{\"accessToken\":\"abc123\",\"tokenRequire\":false}","success":true}""");

        Assert.Equal(CommunityApiStatus.Success, result.Status);
        Assert.Equal("abc123", result.Value!.Value);
    }

    [Fact]
    public void 访问令牌_data是对象_10902也算成功()
    {
        var result = CommunityParser.ParseAccessToken("""{"code":10902,"data":{"accessToken":"xyz"}}""");

        Assert.Equal("xyz", result.Value!.Value);
    }

    [Theory]
    [InlineData("""{"code":200,"data":"{}"}""")]
    [InlineData("""{"code":200,"data":"not json"}""")]
    [InlineData("""{"code":200}""")]
    public void 访问令牌_拿不到_InvalidResponse(string json)
    {
        Assert.Equal(CommunityApiStatus.InvalidResponse, CommunityParser.ParseAccessToken(json).Status);
    }

    [Theory]
    [InlineData("""{"success":true,"msg":"验证码发送成功"}""")]
    [InlineData("""{"code":200,"msg":"请求成功"}""")]
    [InlineData("""{"code":0}""")]
    public void 发验证码_成功(string json)
    {
        Assert.True(CommunityParser.ParseSmsResult(json).IsSuccess);
    }

    [Fact]
    public void 发验证码_失败_保留code和msg()
    {
        var result = CommunityParser.ParseSmsResult("""{"code":1001,"msg":"发送过于频繁","success":false}""");

        Assert.Equal(CommunityApiStatus.ServerError, result.Status);
        Assert.Equal(1001, result.Code);
        Assert.Equal("发送过于频繁", result.Message);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"success":false}""")]
    public void 发验证码_格式不对_InvalidResponse(string json)
    {
        Assert.Equal(CommunityApiStatus.InvalidResponse, CommunityParser.ParseSmsResult(json).Status);
    }

    [Fact]
    public void 登录_成功_带上设备码()
    {
        var result = CommunityParser.ParseLogin("""{"code":200,"msg":"请求成功","data":{"token":"tok"}}""", "dev");

        Assert.Equal(new CommunityCredential("tok", "dev"), result.Value);
    }

    [Fact]
    public void 登录_没有token_InvalidResponse()
    {
        Assert.Equal(CommunityApiStatus.InvalidResponse, CommunityParser.ParseLogin("""{"code":200,"data":{}}""", "dev").Status);
    }

    [Fact]
    public void 登录_失败_都算ServerError()
    {
        var wrongCode = CommunityParser.ParseLogin("""{"code":130,"msg":"验证码错误"}""", "dev");
        var mentionsToken = CommunityParser.ParseLogin("""{"code":220,"msg":"token 生成失败"}""", "dev");

        Assert.Equal(CommunityApiStatus.ServerError, wrongCode.Status);
        Assert.Equal("验证码错误", wrongCode.Message);
        Assert.Equal(CommunityApiStatus.ServerError, mentionsToken.Status);
    }

    [Theory]
    [InlineData("13800138000", true)]
    [InlineData("19912345678", true)]
    [InlineData("12800138000", false)]
    [InlineData("1380013800", false)]
    [InlineData("138001380001", false)]
    [InlineData("1380013800a", false)]
    public void 手机号格式(string mobile, bool valid)
    {
        Assert.Equal(valid, CommunityApi.IsValidMobile(mobile));
    }

    [Fact]
    public void 新设备码_32位十六进制_每次不同()
    {
        var a = CommunityApi.NewDeviceId();

        Assert.Matches("^[0-9a-f]{32}$", a);
        Assert.NotEqual(a, CommunityApi.NewDeviceId());
    }

    [Fact]
    public void 访问令牌_ToString_不输出内容()
    {
        Assert.DoesNotContain("abc123", new AccessToken("abc123").ToString());
    }
}
