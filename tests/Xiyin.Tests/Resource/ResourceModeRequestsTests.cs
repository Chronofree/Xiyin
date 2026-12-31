using Xiyin.Core.Resource;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class ResourceModeRequestsTests
{
    private readonly InMemorySettingStore _settings = new();
    private readonly ResourceModeRequests _requests;

    public ResourceModeRequestsTests() => _requests = new ResourceModeRequests(_settings);

    [Fact]
    public void 读出后清除()
    {
        _requests.Set("4.0.0", ResourceMode.Minimal);

        Assert.Equal(ResourceMode.Minimal, _requests.Take("4.0.0"));
        Assert.Null(_requests.Take("4.0.0"));
    }

    [Fact]
    public void 目标版本对不上_不用并清除()
    {
        _requests.Set("4.0.0", ResourceMode.Minimal);

        Assert.Null(_requests.Take("4.1.0"));
        Assert.Equal("", _settings.Get(SettingKeys.ResourceModeRequest));
    }

    [Fact]
    public void 记住最近一次的模式()
    {
        Assert.Null(_requests.Last);

        _requests.Remember(ResourceMode.Minimal);

        Assert.Equal(ResourceMode.Minimal, _requests.Last);
    }

    [Theory]
    [InlineData("4.0.0")]
    [InlineData("4.0.0|Lite")]
    [InlineData("4.0.0|5")]
    public void 内容不对_当作没有(string value)
    {
        _settings.Set(SettingKeys.ResourceModeRequest, value);

        Assert.Null(_requests.Take("4.0.0"));
    }
}
