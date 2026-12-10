using System.Diagnostics;
using Xiyin.Core.Game;

namespace Xiyin.Core.Resource;

public interface IOfficialLauncherMonitor
{
    // 这个游戏目录所属的官方启动器是否在运行
    bool IsRunning(string gameDirectory);
}

public sealed class OfficialLauncherMonitor : IOfficialLauncherMonitor
{
    private static readonly string[] ProcessNames = ["launcher_main", "launcher"];

    public bool IsRunning(string gameDirectory)
    {
        // 官方启动器装在游戏目录的上一级
        if (Directory.GetParent(gameDirectory.TrimEnd('\\', '/'))?.FullName is not { } root)
        {
            return false;
        }

        var prefix = root.TrimEnd('\\') + "\\";
        foreach (var name in ProcessNames)
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    if (GameProcessMonitor.NativeProcess.GetPath(process.Id) is { } path
                        && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }
}
