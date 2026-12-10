using System.Text;
using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class CredentialProtectorTests
{
    private static readonly CommunityCredential Sample = new("tok-测试-123456", "DEV0123456789abcdef");

    [Fact]
    public void 加密后能解开_内容不变()
    {
        var protector = new DpapiCredentialProtector();

        var data = protector.Protect(Sample);

        Assert.Equal(Sample, protector.Unprotect(data));
    }

    [Fact]
    public void 加密结果里看不到明文()
    {
        var data = new DpapiCredentialProtector().Protect(Sample);
        var text = Encoding.UTF8.GetString(data);

        Assert.DoesNotContain("tok-", text);
        Assert.DoesNotContain("DEV0123456789", text);
    }

    [Fact]
    public void 数据损坏_返回null()
    {
        var protector = new DpapiCredentialProtector();
        var data = protector.Protect(Sample);
        data[^1] ^= 0xFF;

        Assert.Null(protector.Unprotect(data));
        Assert.Null(protector.Unprotect([1, 2, 3]));
    }

    [Fact]
    public void 格式_写出再读回()
    {
        Assert.Equal(Sample, CredentialFormat.Read(CredentialFormat.Write(Sample)));
    }

    [Fact]
    public void 格式不对_返回null()
    {
        Assert.Null(CredentialFormat.Read("{}"u8.ToArray()));
        Assert.Null(CredentialFormat.Read("{\"token\":\"\",\"deviceId\":\"d\"}"u8.ToArray()));
        Assert.Null(CredentialFormat.Read("not json"u8.ToArray()));
    }

    [Fact]
    public void ToString_不输出登录信息()
    {
        var text = Sample.ToString();

        Assert.DoesNotContain("tok-", text);
        Assert.DoesNotContain("DEV0", text);
    }
}
