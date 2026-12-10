namespace Xiyin.Core.Lifecycle;

public enum ProcessRole
{
    // 界面进程：主窗口
    Window,

    // 后台进程：托盘、游戏监视、时长记录，不加载 WinUI
    Background,
}

public static class ProcessRoles
{
    public const string BackgroundArgument = "--background";

    public const string RestoreArgument = "--restore";

    public static ProcessRole FromArguments(IReadOnlyList<string> args) =>
        args.Any(a => string.Equals(a, BackgroundArgument, StringComparison.OrdinalIgnoreCase))
            ? ProcessRole.Background
            : ProcessRole.Window;

    public static bool IsRestore(IReadOnlyList<string> args) =>
        args.Any(a => string.Equals(a, RestoreArgument, StringComparison.OrdinalIgnoreCase));
}