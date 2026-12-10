using Xiyin.Core.Storage;
using Xiyin.Core.Wallpaper;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Wallpaper;

public sealed class WallpaperSettingsTests
{
    [Fact]
    public void 从没保存过_官方壁纸_播放视频_没有手动暂停()
    {
        Assert.Equal(new WallpaperOptions(), new WallpaperSettings(new InMemorySettingStore()).Get());
    }

    [Fact]
    public void 保存后读出来一模一样()
    {
        var settings = new WallpaperSettings(new InMemorySettingStore());
        var options = new WallpaperOptions(WallpaperSource.Custom, @"D:\壁纸\海边.jpg", PlayVideo: false, ManuallyPaused: true);

        settings.Save(options);

        Assert.Equal(options, settings.Get());
    }

    [Fact]
    public void 存储里是认不出的值_退回默认值()
    {
        var store = new InMemorySettingStore();
        store.Set(SettingKeys.WallpaperSource, "Video");
        store.Set(SettingKeys.WallpaperPlayVideo, "也许");

        Assert.Equal(new WallpaperOptions(), new WallpaperSettings(store).Get());
    }
}