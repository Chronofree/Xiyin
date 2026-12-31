using Xiyin.Core.Gacha;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Gacha;

public sealed class GachaSettingsTests
{
    [Fact]
    public void 从没设置过_没有选中的账号_新手卡池收起()
    {
        var settings = new GachaSettings(new InMemorySettingStore());

        Assert.Null(settings.GetSelectedPlayer());
        Assert.False(settings.GetBeginnerExpanded());
        Assert.False(settings.GetSkipCopyLinkWarning());
        Assert.False(settings.GetSkipFirstFiveStar("100000001", 1));
    }

    [Fact]
    public void 保存后重新读取()
    {
        var store = new InMemorySettingStore();
        var settings = new GachaSettings(store);
        settings.SetSelectedPlayer("100000001");
        settings.SetBeginnerExpanded(true);
        settings.SetSkipCopyLinkWarning(true);
        settings.SetSkipFirstFiveStar("100000001", 1, true);

        var again = new GachaSettings(store);
        Assert.Equal("100000001", again.GetSelectedPlayer());
        Assert.True(again.GetBeginnerExpanded());
        Assert.True(again.GetSkipCopyLinkWarning());
        Assert.True(again.GetSkipFirstFiveStar("100000001", 1));
    }

    [Fact]
    public void 不计第一个五星_每个UID的每个卡池分开()
    {
        var settings = new GachaSettings(new InMemorySettingStore());
        settings.SetSkipFirstFiveStar("100000001", 1, true);

        Assert.True(settings.GetSkipFirstFiveStar("100000001", 1));
        Assert.False(settings.GetSkipFirstFiveStar("100000001", 2));
        Assert.False(settings.GetSkipFirstFiveStar("100000002", 1));
    }

    [Fact]
    public void 不计第一个五星_旧版全局打开过_没单独设置的卡池都算打开()
    {
        var store = new InMemorySettingStore();
        store.Set(SettingKeys.GachaSkipFirstFiveStar, "True");
        var settings = new GachaSettings(store);
        settings.SetSkipFirstFiveStar("100000001", 2, false);

        Assert.True(settings.GetSkipFirstFiveStar("100000001", 1));
        Assert.True(settings.GetSkipFirstFiveStar("100000002", 2));
        Assert.False(settings.GetSkipFirstFiveStar("100000001", 2));
    }

    [Fact]
    public void 不计第一个五星_存的内容坏了_当作没设置过()
    {
        var store = new InMemorySettingStore();
        store.Set(SettingKeys.GachaSkipFirstFiveStarPools, "不是 JSON");
        var settings = new GachaSettings(store);

        Assert.False(settings.GetSkipFirstFiveStar("100000001", 1));

        settings.SetSkipFirstFiveStar("100000001", 1, true);
        Assert.True(settings.GetSkipFirstFiveStar("100000001", 1));
    }

    [Fact]
    public void 存的内容无法识别_新手卡池按默认收起()
    {
        var store = new InMemorySettingStore();
        store.Set(SettingKeys.GachaBeginnerExpanded, "不是布尔值");

        Assert.False(new GachaSettings(store).GetBeginnerExpanded());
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