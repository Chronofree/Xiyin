namespace Xiyin.Core.Game;

public enum NoticeKind
{
    Info,
    Success,
    Warning,
    Error,
}

public sealed record Notice(NoticeKind Kind, string Title, string Text)
{
    public TimeSpan DisplayTime => Kind == NoticeKind.Error ? TimeSpan.FromSeconds(8) : TimeSpan.FromSeconds(4);
}

public static class LaunchMessages
{
    private static readonly Notice NotFound = new(NoticeKind.Warning, "未找到游戏",
        "请点击“选择游戏目录”，手动指定鸣潮的安装位置。");

    public static Notice For(LaunchOutcome outcome) => outcome.Result switch
    {
        GameLaunchResult.Started when outcome.HasOtherBundles => new(NoticeKind.Info,
            $"已使用{outcome.Bundle?.DisplayName}包体启动",
            "检测到多个资源包体，可以在设置中切换。"),
        GameLaunchResult.Started => new(NoticeKind.Success,
            "游戏启动中",
            $"已使用{outcome.Bundle?.DisplayName ?? "自定义参数中的"}包体，首次加载可能需要一些时间。"),
        GameLaunchResult.AlreadyRunning => new(NoticeKind.Info, "游戏已在运行", ""),
        GameLaunchResult.GameNotFound => NotFound,
        GameLaunchResult.BundleNotFound => new(NoticeKind.Error,
            "无法确定资源包体",
            "缺少包体信息。请先使用官方启动器完成一次下载或修复，再在主页“⋯”菜单中选择“重新读取游戏信息”；也可在设置中手动添加 -krqlv 参数。"),
        GameLaunchResult.CustomProgramNotFound => new(NoticeKind.Error,
            "未找到自定义启动程序",
            string.IsNullOrWhiteSpace(outcome.ProgramPath)
                ? "尚未选择程序，请在设置的“高级启动”中选择。"
                : $"{outcome.ProgramPath} 不存在，请在设置的“高级启动”中重新选择。"),
        GameLaunchResult.Cancelled => new(NoticeKind.Warning,
            "已取消启动",
            "启动游戏需要管理员权限，请在弹出的窗口中点击“是”。"),
        _ => new(NoticeKind.Error,
            "启动失败",
            "无法启动游戏，请使用官方启动器检查游戏文件是否完整。"),
    };

    public static Notice DirectoryFound(string directory) =>
        new(NoticeKind.Success, "已找到游戏", directory);

    public static Notice DirectoryInvalid() =>
        new(NoticeKind.Error, "不是鸣潮的安装目录",
            $"所选文件夹中未找到 {GameDirectory.StartExeName}。请选择鸣潮的安装目录，例如 E:\\Wuthering Waves。");

    public static Notice Reimported(GameInstallInfo? info, string? preferredBundle)
    {
        if (info is null)
        {
            return NotFound;
        }

        if (info.Bundles.Count == 0)
        {
            return new(NoticeKind.Warning, "未读取到包体信息",
                "已保留原来的记录。请先使用官方启动器完成一次下载或修复。");
        }

        var bundle = ResourceBundles.ChooseDefault(info.Bundles, preferredBundle);
        return new(NoticeKind.Success, "已重新读取游戏信息",
            $"版本 {bundle?.Version ?? "未知"} · {bundle?.DisplayName}");
    }

    public static Notice LaunchTimedOut() =>
        new(NoticeKind.Warning, "未检测到游戏",
            $"启动后 {(int)GameSessionTracker.LaunchTimeout.TotalSeconds} 秒内未检测到游戏进程。游戏可能仍在加载或更新，也可能启动失败。请稍后重试，或使用官方启动器检查游戏文件。");
}