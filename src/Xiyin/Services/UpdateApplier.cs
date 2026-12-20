using System.ComponentModel;
using System.Diagnostics;
using Xiyin.Core.AppUpdate;
using Xiyin.Core.Gacha;
using Xiyin.Core.Logging;
using Xiyin.Core.Storage;

namespace Xiyin.Services;

// 安装更新：界面里点“立即更新”后，启动 _update 里的新版本进入这个模式；
// 它不显示窗口、不读数据库，等旧进程都退出后替换程序文件，再启动程序目录里的汐音
public static class UpdateApplier
{
    private static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(30);

    public static int Run(IReadOnlyList<string> args)
    {
        if (ApplyUpdateRequest.Parse(args) is not { } request)
        {
            return 1;
        }

        // 日志写到程序目录的 data 里，不是 _update
        Log.Start(DataPaths.CreateDefault(request.AppDirectory).LogDirectory, LogRoles.Update, GachaTransfer.EntryVersion());
        Log.Info("更新", $"等待 {request.WaitFor.Count} 个旧进程退出");
        foreach (var pid in request.WaitFor)
        {
            WaitForExit(pid);
        }

        var updated = true;
        try
        {
            AppUpdateInstaller.Apply(request.AppDirectory, AppUpdateInstaller.StagingOf(request.AppDirectory));
            Log.Info("更新", "程序文件已替换");
        }
        catch (AppUpdateException e)
        {
            Log.Error("更新", "替换失败，已恢复", e);
            updated = false;
        }

        Start(request.AppDirectory, updated ? ApplyUpdateRequest.UpdatedArgument : ApplyUpdateRequest.FailedArgument);
        Log.Shutdown();
        return updated ? 0 : 1;
    }

    // 启动 _update 里的新版本，再让后台和窗口一起退出（后台会先保存时长）
    public static void Launch(string staging, BackgroundLink background)
    {
        var request = new ApplyUpdateRequest(AppContext.BaseDirectory.TrimEnd('\\', '/'), OwnProcesses());
        var start = new ProcessStartInfo(Path.Combine(staging, AppUpdateInstaller.ExeName))
        {
            UseShellExecute = false,
            WorkingDirectory = staging,
        };
        foreach (var argument in request.ToArguments())
        {
            start.ArgumentList.Add(argument);
        }

        Log.Info("更新", "启动新版本安装更新，汐音即将退出");
        Process.Start(start)?.Dispose();
        background.ExitAll();
    }

    // 这个程序目录里运行的汐音：当前窗口和后台进程
    private static List<int> OwnProcesses()
    {
        var self = Environment.ProcessId;
        var exe = Environment.ProcessPath;
        var result = new List<int> { self };
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(AppUpdateInstaller.ExeName)))
        {
            using (process)
            {
                try
                {
                    if (process.Id != self && string.Equals(process.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase))
                    {
                        result.Add(process.Id);
                    }
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException)
                {
                }
            }
        }

        return result;
    }

    private static void WaitForExit(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            process.WaitForExit(ExitWait);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
        }
    }

    private static void Start(string directory, string argument)
    {
        var start = new ProcessStartInfo(Path.Combine(directory, AppUpdateInstaller.ExeName))
        {
            UseShellExecute = false,
            WorkingDirectory = directory,
        };
        start.ArgumentList.Add(argument);
        Process.Start(start)?.Dispose();
    }
}
