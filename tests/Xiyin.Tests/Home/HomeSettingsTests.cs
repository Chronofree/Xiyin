using Xiyin.Core.Home;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Home;

public sealed class HomeSettingsTests
{
    [Fact]
    public void 从没设置过_默认显示信息卡()
    {
        Assert.True(new HomeSettings(new InMemorySettingStore()).GetShowInfoCard());
    }

    [Fact]
    public void 关闭后保存_重新读取仍是关闭()
    {
        var store = new InMemorySettingStore();
        new HomeSettings(store).SetShowInfoCard(false);

        Assert.False(new HomeSettings(store).GetShowInfoCard());
    }

    [Fact]
    public void 存的内容无法识别_按默认显示()
    {
        var store = new InMemorySettingStore();
        store.Set(SettingKeys.HomeShowInfoCard, "不是布尔值");

        Assert.True(new HomeSettings(store).GetShowInfoCard());
    }
}