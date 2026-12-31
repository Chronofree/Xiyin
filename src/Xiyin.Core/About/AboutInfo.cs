namespace Xiyin.Core.About;

// 关于页的一项：开源组件或致谢的项目；Note 只放在悬停提示里
public sealed record AboutLink(string Name, string Url, string? License = null, string? Note = null)
{
    public string ToolTip => string.Join(" · ", new[] { License, Note }.Where(s => !string.IsNullOrEmpty(s)));
}

// 关于页的固定内容；版权和许可证要与仓库的 LICENSE 一致
public static class AboutInfo
{
    public const string Name = "汐音";
    public const string Tagline = "鸣潮助手";
    public const string Copyright = "© 2026 Chronofree";
    public const string License = "MIT 许可证";
    public const string ProjectUrl = "https://github.com/Chronofree/Xiyin";

    public const string Disclaimer =
        "非官方第三方工具，与库洛游戏无关联，也未获得其授权；仅供学习交流，作者不将其用于商业用途；使用产生的后果由使用者自行承担。";

    public const string Privacy = "个人数据只保存在本机，不会上传给作者或其他第三方。";

    // 随程序发布的组件，以两个项目实际引用的包为准
    public static readonly AboutLink[] Components =
    [
        new("Windows App SDK", "https://github.com/microsoft/WindowsAppSDK", "MIT · 微软软件许可条款", "含 WinUI 3"),
        new(".NET", "https://github.com/dotnet/runtime", "MIT", "含依赖注入、数据保护等基础库"),
        new("CommunityToolkit.Mvvm", "https://github.com/CommunityToolkit/dotnet", "MIT"),
        new("Microsoft.Data.Sqlite", "https://github.com/dotnet/efcore", "MIT"),
        new("SQLitePCLRaw", "https://github.com/ericsink/SQLitePCL.raw", "Apache-2.0"),
        new("SQLite", "https://sqlite.org", "公有领域"),
        new("SharpHPatchZ", "https://github.com/CollapseLauncher/SharpHDiffPatch.Core", "MIT", "移植自 HDiffPatch"),
        new("ZstdSharp", "https://github.com/oleg-st/ZstdSharp", "MIT"),
        new("Hi3Helper.ZstdNet", "https://github.com/CollapseLauncher/Hi3Helper.ZstdNet", "BSD-3-Clause", "含 zstd"),
        new("WebView2", "https://developer.microsoft.com/microsoft-edge/webview2/", "BSD-3-Clause", "用于登录验证"),
    ];

    public static readonly AboutLink[] Credits =
    [
        new("WutheringWavesTool", "https://github.com/leck995/WutheringWavesTool", Note: "功能参考"),
        new("Starward", "https://github.com/Scighost/Starward", Note: "界面与架构参考"),
        new("Collapse", "https://github.com/CollapseLauncher/Collapse", Note: "界面与架构参考"),
        new("Snap Hutao", "https://github.com/DGP-Studio/Snap.Hutao", Note: "界面与架构参考"),
        new("鸣潮抽卡系统简析", "https://www.bilibili.com/read/cv34870533/", Note: "抽卡概率出处，作者一棵平衡树，数据由 WuwaTracker 提供"),
    ];
}
