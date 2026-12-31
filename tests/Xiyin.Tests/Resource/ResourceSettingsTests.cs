using Xiyin.Core.Resource;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class ResourceSettingsTests
{
    private readonly InMemorySettingStore _store = new();

    [Fact]
    public void 默认不限速()
    {
        Assert.Null(new ResourceSettings(_store).GetSpeedLimit());
    }

    [Fact]
    public void 保存后读回_并通知()
    {
        var settings = new ResourceSettings(_store);
        long? notified = -1;
        settings.SpeedLimitChanged += limit => notified = limit;

        settings.SetSpeedLimit(10 * 1024 * 1024);

        Assert.Equal(10 * 1024 * 1024, new ResourceSettings(_store).GetSpeedLimit());
        Assert.Equal(10 * 1024 * 1024, notified);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    [InlineData(-5L)]
    public void 空_零_负数都表示不限速(long? value)
    {
        var settings = new ResourceSettings(_store);

        settings.SetSpeedLimit(value);

        Assert.Null(settings.GetSpeedLimit());
    }

    [Fact]
    public void 游戏运行时暂停预下载_默认打开_关闭后读回()
    {
        Assert.True(new ResourceSettings(_store).PausePredownloadInGame);

        new ResourceSettings(_store).PausePredownloadInGame = false;
        Assert.False(new ResourceSettings(_store).PausePredownloadInGame);

        new ResourceSettings(_store).PausePredownloadInGame = true;
        Assert.True(new ResourceSettings(_store).PausePredownloadInGame);
    }

    [Fact]
    public void 设置里的内容不是数字_当作不限速()
    {
        _store.Set(SettingKeys.ResourceSpeedLimit, "10MB");

        Assert.Null(new ResourceSettings(_store).GetSpeedLimit());
    }
}
