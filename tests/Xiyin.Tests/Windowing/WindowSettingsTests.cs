using Xiyin.Core.Storage;
using Xiyin.Core.Windowing;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Windowing;

public sealed class WindowSettingsTests
{
    [Fact]
    public void 从没选择过_关闭时询问()
    {
        Assert.Equal(CloseAction.Ask, new WindowSettings(new InMemorySettingStore()).GetCloseAction());
    }

    [Theory]
    [InlineData(CloseAction.Tray)]
    [InlineData(CloseAction.Exit)]
    public void 保存后重新读取_是同一个选择(CloseAction action)
    {
        var store = new InMemorySettingStore();
        new WindowSettings(store).SetCloseAction(action);

        Assert.Equal(action, new WindowSettings(store).GetCloseAction());
    }

    [Theory]
    [InlineData("Minimize")]
    [InlineData("5")]
    [InlineData("")]
    public void 存的内容无法识别_按没选择过处理(string stored)
    {
        var store = new InMemorySettingStore();
        store.Set(SettingKeys.WindowCloseAction, stored);

        Assert.Equal(CloseAction.Ask, new WindowSettings(store).GetCloseAction());
    }

    [Fact]
    public void 从没保存过位置_返回空()
    {
        Assert.Null(new WindowSettings(new InMemorySettingStore()).GetPlacement());
    }

    [Fact]
    public void 位置保存后重新读取_一样()
    {
        var store = new InMemorySettingStore();
        var placement = new WindowPlacement(new PixelRect(-8, 40, 1944, 1092), 1.25, true);

        new WindowSettings(store).SetPlacement(placement);

        Assert.Equal("-8,40,1944,1092,1.25,1", store.Get(SettingKeys.WindowPlacement));
        Assert.Equal(placement, new WindowSettings(store).GetPlacement());
    }

    [Theory]
    [InlineData("")]
    [InlineData("1,2,3")]
    [InlineData("a,b,c,d,1,0")]
    [InlineData("0,0,0,720,1,0")]
    [InlineData("0,0,1280,720,0,0")]
    [InlineData("0,0,1280,720,1,2")]
    public void 位置存的内容无法识别_按没保存过处理(string stored)
    {
        var store = new InMemorySettingStore();
        store.Set(SettingKeys.WindowPlacement, stored);

        Assert.Null(new WindowSettings(store).GetPlacement());
    }
}