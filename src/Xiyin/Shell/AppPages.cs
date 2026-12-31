using Xiyin.Features.About;
using Xiyin.Features.AccountInfo;
using Xiyin.Features.Gacha;
using Xiyin.Features.Launcher;
using Xiyin.Features.PlayTime;
using Xiyin.Features.Resource;
using Xiyin.Features.Screenshot;
using Xiyin.Features.Setting;

namespace Xiyin.Shell;

// 应用里的页面；导航和跳转都用它，不手写页面名
public enum AppPage
{
    Home,
    Gacha,
    PlayTime,
    Screenshot,
    AccountInfo,
    Resource,
    Setting,
    About,
}

// ShortName：导航里放不下全名时用的简写
public sealed record AppPageInfo(AppPage Page, string Glyph, string Name, Type PageType, string? ShortName = null)
{
    public string NavName => ShortName ?? Name;
}

public static class AppPages
{
    // 顺序就是导航里的顺序；用数组初始化，避免 CsWinRT 的裁剪警告
    public static IReadOnlyList<AppPageInfo> All { get; } = new AppPageInfo[]
    {
        new(AppPage.Home, "\uE80F", "主页", typeof(HomePage)),
        new(AppPage.Gacha, "\uE734", "抽卡", typeof(GachaPage)),
        new(AppPage.PlayTime, "\uE823", "时长", typeof(PlayTimePage)),
        new(AppPage.Screenshot, "\uE722", "截图", typeof(ScreenshotPage)),
        new(AppPage.AccountInfo, "\uE77B", "账号信息", typeof(AccountInfoPage), "账号"),
        new(AppPage.Resource, "\uE896", "资源", typeof(ResourcePage)),
        new(AppPage.Setting, "\uE713", "设置", typeof(SettingPage)),
        new(AppPage.About, "\uE946", "关于", typeof(AboutPage)),
    };

    public static AppPageInfo Get(AppPage page) => All.First(p => p.Page == page);
}
