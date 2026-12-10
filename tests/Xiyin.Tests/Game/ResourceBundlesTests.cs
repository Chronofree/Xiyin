using Xiyin.Core.Game;

namespace Xiyin.Tests.Game;

public sealed class ResourceBundlesTests
{
    private const string RealConfig =
        """{"appId":"10003","version":"","state":"","bundles":{"UHD":{"version":"3.8.0","state":"","resourcePacks":["common","uhd"]}}}""";

    private static readonly ResourceBundle Uhd = new("UHD", "uhd");
    private static readonly ResourceBundle Hd = new("HD", "hd");
    private static readonly ResourceBundle Sd = new("SD", "sd");

    [Fact]
    public void Parse_真实配置_读出极致包体()
    {
        var bundles = ResourceBundles.Parse(RealConfig);

        var bundle = Assert.Single(bundles);
        Assert.Equal("UHD", bundle.Name);
        Assert.Equal("uhd", bundle.LaunchValue);
        Assert.Equal("极致", bundle.DisplayName);
    }

    [Fact]
    public void Parse_真实配置_读出包体版本()
    {
        Assert.Equal("3.8.0", Assert.Single(ResourceBundles.Parse(RealConfig)).Version);
    }

    [Theory]
    [InlineData("""{"bundles":{"UHD":{"resourcePacks":["common","uhd"]}}}""")]
    [InlineData("""{"bundles":{"UHD":{"version":"","resourcePacks":["common","uhd"]}}}""")]
    public void Parse_没有版本号或为空_Version为null(string json)
    {
        Assert.Null(Assert.Single(ResourceBundles.Parse(json)).Version);
    }

    [Fact]
    public void Parse_多个包体_全部读出()
    {
        const string json =
            """{"bundles":{"UHD":{"resourcePacks":["common","uhd"]},"HD":{"resourcePacks":["common","hd"]}}}""";

        Assert.Equal([Uhd, Hd], ResourceBundles.Parse(json));
    }

    [Fact]
    public void Parse_没有resourcePacks_用键名小写作为参数值()
    {
        Assert.Equal([new ResourceBundle("XYZ", "xyz")], ResourceBundles.Parse("""{"bundles":{"XYZ":{}}}"""));
    }

    [Theory]
    [InlineData("""{"appId":"10003"}""")]
    [InlineData("不是 JSON")]
    [InlineData("")]
    public void Parse_没有包体或格式错误_返回空列表(string json)
    {
        Assert.Empty(ResourceBundles.Parse(json));
    }

    [Fact]
    public void ChooseDefault_只有一个_就选它()
    {
        var unknown = new ResourceBundle("NEW", "new");
        Assert.Equal(unknown, ResourceBundles.ChooseDefault([unknown], null));
    }

    [Fact]
    public void ChooseDefault_多个且没选过_选清晰度最高的()
    {
        Assert.Equal(Uhd, ResourceBundles.ChooseDefault([Sd, Uhd, Hd], null));
    }

    [Fact]
    public void ChooseDefault_用户选过且还装着_用用户选的()
    {
        Assert.Equal(Hd, ResourceBundles.ChooseDefault([Uhd, Hd], "HD"));
    }

    [Fact]
    public void ChooseDefault_用户选的已经没装了_退回清晰度最高的()
    {
        Assert.Equal(Hd, ResourceBundles.ChooseDefault([Sd, Hd], "UHD"));
    }

    [Fact]
    public void ChooseDefault_一个都没有_返回null()
    {
        Assert.Null(ResourceBundles.ChooseDefault([], null));
    }

    [Theory]
    [InlineData("UHD", "极致")]
    [InlineData("HD", "高清")]
    [InlineData("SD", "流畅")]
    [InlineData("NEW", "NEW")]
    public void DisplayName_三档显示中文_不认识的显示原名(string name, string expected)
    {
        Assert.Equal(expected, new ResourceBundle(name, name.ToLowerInvariant()).DisplayName);
    }
}