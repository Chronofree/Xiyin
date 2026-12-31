using System.Runtime.InteropServices;
using Xiyin.Core.Logging;
using Xiyin.Core.Storage;

namespace Xiyin.Services;

// 启动时发现数据库损坏：询问后恢复。这时读不到主题和设置，窗口也还没创建，所以用系统的消息框
public static class DatabaseRecoveryPrompt
{
    private const string Category = "数据库";

    // 后台退出前最多等资源任务暂停 15 秒
    private static readonly TimeSpan BackgroundWait = TimeSpan.FromSeconds(20);

    // 后台结束后，文件可能还要过一会儿才释放
    private static readonly TimeSpan ReleaseWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(200);

    private const uint YesNo = 0x4;
    private const uint WarningIcon = 0x30;
    private const uint ErrorIcon = 0x10;
    private const uint DefaultNo = 0x100;
    private const uint SetForeground = 0x10000;
    private const int Yes = 6;

    // 返回 false 时退出汐音
    public static bool Run(IDatabaseRecovery recovery, BackgroundLink background)
    {
        if (!recovery.IsDamaged())
        {
            return true;
        }

        var backup = recovery.FindBackup();
        Log.Error(Category, backup is null ? "已损坏，没有可用的备份" : $"已损坏，可用的备份：{Path.GetFileName(backup.Path)}");

        // 新建会丢掉所有记录，默认选“否”
        var type = YesNo | WarningIcon | (backup is null ? DefaultNo : 0);
        if (Show(RecoveryText.Ask(backup), type) != Yes)
        {
            Log.Info(Category, "用户没有恢复，退出");
            return false;
        }

        if (!background.StopBackground(BackgroundWait))
        {
            Log.Warning(Category, "后台没能退出");
            Show(RecoveryText.BackgroundBusy, ErrorIcon);
            return false;
        }

        if (!TryRestore(recovery, backup))
        {
            Show(RecoveryText.Failed, ErrorIcon);
            return false;
        }

        return true;
    }

    private static bool TryRestore(IDatabaseRecovery recovery, DatabaseBackupFile? backup)
    {
        var deadline = DateTime.UtcNow + ReleaseWait;
        while (true)
        {
            try
            {
                recovery.Restore(backup);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (DateTime.UtcNow >= deadline)
                {
                    Log.Error(Category, "恢复失败", e);
                    return false;
                }

                Thread.Sleep(RetryInterval);
            }
        }
    }

    private static int Show(string text, uint type) => MessageBox(0, text, RecoveryText.Title, type | SetForeground);

    [DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(nint owner, string text, string caption, uint type);
}
