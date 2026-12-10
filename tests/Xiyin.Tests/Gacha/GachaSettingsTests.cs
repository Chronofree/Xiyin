using Xiyin.Core.Gacha;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Gacha;

public sealed class GachaSettingsTests
{
    [Fact]
    public void 从没设置过_没有选中的账号_显示新手卡池()
    {
        var settings = new GachaSettings(new InMemorySettingStore());

        Assert.Null(settings.GetSelectedPlayer());
        Assert.True(settings.GetShowBeginnerPools());
        Assert.False(settings.GetSkipFirstFiveStar());
    }

    [Fact]
    public void 保存后重新读取()
    {
        var store = new InMemorySettingStore();
        var settings = new GachaSettings(store);
        settings.SetSelectedPlayer("100000001");
        settings.SetShowBeginnerPools(false);
        settings.SetSkipFirstFiveStar(true);

        var again = new GachaSettings(store);
        Assert.Equal("100000001", again.GetSelectedPlayer());
        Assert.False(again.GetShowBeginnerPools());
        Assert.True(again.GetSkipFirstFiveStar());
    }

    [Fact]
    public void 存的内容无法识别_按默认显示新手卡池()
    {
        var store = new InMemorySettingStore();
        store.Set(SettingKeys.GachaShowBeginnerPools, "不是布尔值");

        Assert.True(new GachaSettings(store).GetShowBeginnerPools());
    }

    [Fact]
    public void 选账号_记住的还在就用它()
    {
        Assert.Equal("2", GachaSettings.ChoosePlayer(["1", "2"], "2"));
    }

    [Fact]
    public void 选账号_记住的不在了_用第一个()
    {
        Assert.Equal("1", GachaSettings.ChoosePlayer(["1", "2"], "3"));
        Assert.Equal("1", GachaSettings.ChoosePlayer(["1", "2"], null));
    }

    [Fact]
    public void 选账号_一个都没有_返回null()
    {
        Assert.Null(GachaSettings.ChoosePlayer([], "1"));
    }
}