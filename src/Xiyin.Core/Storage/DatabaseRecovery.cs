using System.Globalization;
using Microsoft.Data.Sqlite;
using Xiyin.Core.Logging;

namespace Xiyin.Core.Storage;

public interface IDatabaseRecovery
{
    // 只有确定文件损坏才返回 true；被占用、没有权限等情况返回 false
    bool IsDamaged();

    // 最近一份完整的备份，没有时为 null
    DatabaseBackupFile? FindBackup();

    // 损坏的文件改名保留，再换成备份；backup 为 null 时不放新文件，打开时会新建。
    // 文件被占用时抛出 IOException 或 UnauthorizedAccessException，原来的文件不变
    void Restore(DatabaseBackupFile? backup);
}

// 在打开数据库之前使用；恢复时其他进程必须已经退出
public sealed class DatabaseRecovery(string databasePath, IDatabaseBackup backups, TimeProvider time) : IDatabaseRecovery
{
    private const string Category = "数据库";

    // 先改名附带的文件，最后改名数据库：中途断电时，下次仍能发现损坏，旧的 -wal 也不会混进新的数据库
    private static readonly string[] Suffixes = ["-wal", "-shm", ""];

    private readonly string _incoming = databasePath + ".restore";

    public bool IsDamaged()
    {
        FinishInterrupted();
        if (!File.Exists(databasePath))
        {
            return false;
        }

        // 断电后可能变成空文件，SQLite 会当成新的数据库
        if (new FileInfo(databasePath).Length == 0)
        {
            return backups.List().Count > 0;
        }

        try
        {
            using var connection = SqliteFile.Open(databasePath, SqliteOpenMode.ReadOnly);
            return !SqliteFile.IsQuickIntact(connection);
        }
        catch (SqliteException e)
        {
            Log.Warning(Category, "检查时出错", e);
            return SqliteFile.IsDamage(e);
        }
    }

    public DatabaseBackupFile? FindBackup() => backups.List().FirstOrDefault(IsUsable);

    public void Restore(DatabaseBackupFile? backup)
    {
        // 用复制，备份本身保留
        if (backup is not null)
        {
            File.Copy(backup.Path, _incoming, overwrite: true);
        }

        MoveDamagedAway();
        if (backup is not null)
        {
            File.Move(_incoming, databasePath);
        }

        Log.Info(Category, backup is null ? "已新建，损坏的文件已保留" : $"已用 {Path.GetFileName(backup.Path)} 恢复，损坏的文件已保留");
    }

    // 上次恢复到最后一步时中断：数据库已经移走，备份还没改名
    private void FinishInterrupted()
    {
        if (!File.Exists(databasePath) && File.Exists(_incoming))
        {
            File.Move(_incoming, databasePath);
            Log.Info(Category, "已完成上次中断的恢复");
        }
    }

    // 有一个移不走就全部放回去
    private void MoveDamagedAway()
    {
        var stamp = TimeZoneInfo.ConvertTime(time.GetUtcNow(), time.LocalTimeZone).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var target = Path.Combine(Path.GetDirectoryName(databasePath)!, $"data-damaged-{stamp}.db");
        var moved = new List<string>();
        try
        {
            foreach (var suffix in Suffixes.Where(s => File.Exists(databasePath + s)))
            {
                File.Move(databasePath + suffix, target + suffix, overwrite: true);
                moved.Add(suffix);
            }
        }
        catch
        {
            foreach (var suffix in moved)
            {
                File.Move(target + suffix, databasePath + suffix);
            }

            File.Delete(_incoming);
            throw;
        }
    }

    private static bool IsUsable(DatabaseBackupFile file)
    {
        try
        {
            if (new FileInfo(file.Path).Length == 0)
            {
                return false;
            }

            using var connection = SqliteFile.Open(file.Path, SqliteOpenMode.ReadOnly);
            return SqliteFile.IsIntact(connection);
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException)
        {
            Log.Warning(Category, $"{Path.GetFileName(file.Path)} 不能用来恢复", e);
            return false;
        }
    }
}

public static class RecoveryText
{
    public const string Title = "汐音数据文件已损坏";
    public const string BackgroundBusy = "后台程序未能退出，暂时无法恢复。请从任务管理器结束 Xiyin.exe 后重新打开汐音。";
    public const string Failed = "未能替换数据文件，原有文件没有改动。请关闭正在使用它的程序后重新打开汐音，原因已写入日志。";

    public static string Ask(DatabaseBackupFile? backup) => backup is null
        ? "设置、抽卡记录和游戏时长暂时无法读取，且没有可用的备份。\n\n"
            + "是否新建数据文件？抽卡记录和游戏时长将重新开始记录，社区账号需要重新登录。损坏的文件将保留。\n\n选择“否”将退出汐音。"
        : "设置、抽卡记录和游戏时长暂时无法读取。\n\n"
            + $"是否使用 {BackupText.Time(backup)} 的备份恢复？此后新增的记录将丢失，损坏的文件将保留。\n\n选择“否”将退出汐音。";
}
