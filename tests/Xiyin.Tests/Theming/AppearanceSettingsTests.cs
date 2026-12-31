using Xiyin.Core.Storage;
using Xiyin.Core.Theming;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Theming;

public sealed class AppearanceSettingsTests
{
    private static readonly RgbColor Coral = new(0xE0, 0x7A, 0x5F);
    private static readonly RgbColor WarmWhite = new(0xF3, 0xEB, 0xDD);
    private static readonly RgbColor InkBlue = new(0x1E, 0x2A, 0x38);

    [Fact]
    public void 从没保存过_全部是默认值()
    {
        var settings = new AppearanceSettings(new InMemorySettingStore());

        // 默认：深色、主题色跟随壁纸、字体颜色自动
        Assert.Equal(new AppearanceOptions(), settings.Get());
        Assert.Equal(ThemeMode.Dark, settings.Get().Theme);
    }

    [Fact]
    public void 保存后读出来一模一样()
    {
        var settings = new AppearanceSettings(new InMemorySettingStore());
        var options = new AppearanceOptions(ThemeMode.Dark, Coral, WarmWhite, InkBlue);

        settings.Save(options);

        Assert.Equal(options, settings.Get());
    }

    [Fact]
    public void 以前选的跟随系统_变成跟随壁纸()
    {
        var store = new InMemorySettingStore();
        store.Set(SettingKeys.AppearanceTheme, "System");

        Assert.Equal(ThemeMode.Wallpaper, new AppearanceSettings(store).Get().Theme);
    }

    [Fact]
    public void 壁纸明暗_没存过当作暗_存过能读出来()
    {
        var settings = new AppearanceSettings(new InMemorySettingStore());
        Assert.False(settings.GetWallpaperIsBright());

        settings.SaveWallpaperIsBright(true);

        Assert.True(settings.GetWallpaperIsBright());
    }

    [Fact]
    public void 颜色改回默认后_读出来是null()
    {
        var settings = new AppearanceSettings(new InMemorySettingStore());
        settings.Save(new AppearanceOptions(AccentColor: Coral, TextColorDark: WarmWhite));

        settings.Save(new AppearanceOptions());

        var options = settings.Get();
        Assert.Null(options.AccentColor);
        Assert.Null(options.TextColorDark);
    }

    [Fact]
    public void 存储里是认不出的值_退回默认值()
    {
        var store = new InMemorySettingStore();
        store.Set(SettingKeys.AppearanceTheme, "Purple");
        store.Set(SettingKeys.AppearanceAccentColor, "red");

        Assert.Equal(new AppearanceOptions(), new AppearanceSettings(store).Get());
    }
}