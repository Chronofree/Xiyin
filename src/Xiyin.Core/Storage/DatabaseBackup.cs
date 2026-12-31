using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Xiyin.Core.Logging;
using Xiyin.Core.Resource;

namespace Xiyin.Core.Storage;

public enum BackupResult
{
    Done,

    // 还不到时间，或者另一个进程刚备份过
    NotNeeded,

    // 还没有数据库
    NoDatabase,

    NoSpace,

    // 另一个进程正在备份
    Busy,

    Failed,
}

// Version：备份时汐音的版本；BeforeUpdate：更新到这个版本后、打开数据库之前备份的
public sealed record DatabaseBackupFile(string Path, DateTimeOffset At, string Version, bool BeforeUpdate);

public interface IDatabaseBackup
{
    string Folder { get; }

    DatabaseBackupFile? Latest();

    // 新的在前；比现在还晚的排在最后，清理时先删
    IReadOnlyList<DatabaseBackupFile> List();

    // 打开数据库之前调用：这个版本第一次启动时备份
    BackupResult RunBeforeOpen();

    // 距上次满 7 天时备份
    BackupResult RunIfDue();

    BackupResult RunNow();
}

// 时间和版本写在文件名里，不打开数据库就能判断。界面和后台是两个进程，用命名锁保证不重复
public sealed partial class DatabaseBackup(
    string databasePath,
    string folder,
    string lockName,
    string version,
    TimeProvider time,
    Func<string, long?>? freeSpace = null) : IDatabaseBackup
{
    public const int Keep = 3;

    // 更新前的单独保留，不占上面的份数
    public const int KeepBeforeUpdate = 1;

    // 备份后至少还要剩这么多
    public const long MinFreeBytes = 10 * 1024 * 1024;

    public static readonly TimeSpan Interval = TimeSpan.FromDays(7);

    private const string Category = "备份";
    private const string TimeFormat = "yyyyMMdd-HHmmss";
    private const string TempExtension = ".tmp";
    private const string UpdateMark = "-update";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly TimeSpan LockWait = TimeSpan.FromSeconds(10);

    // 刚写好的文件可能正被杀毒软件扫描，数据库也可能正被另一个连接占用：稍等再试，共约 1.5 秒
    private static readonly TimeSpan[] RetryWaits =
        [.. new[] { 100, 200, 400, 800 }.Select(ms => TimeSpan.FromMilliseconds(ms))];

    private readonly Func<string, long?> _freeSpace = freeSpace ?? DiskSpace.FreeBytes;

    public string Folder => folder;

    public DatabaseBackupFile? Latest() => List().FirstOrDefault();

    public BackupResult RunBeforeOpen() => Run(beforeUpdate: true, () => List().All(f => f.Version != version));

    // 系统时间调回去过时，不看比现在还晚的
    public BackupResult RunIfDue() => Run(beforeUpdate: false, () =>
    {
        var now = time.GetUtcNow();
        return !List().Any(f => f.At <= now && now - f.At < Interval);
    });

    public BackupResult RunNow() => Run(beforeUpdate: false, () => true);

    public IReadOnlyList<DatabaseBackupFile> List()
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var now = time.GetUtcNow();
        return Directory.EnumerateFiles(folder, "data-*.db")
            .Select(Parse)
            .OfType<DatabaseBackupFile>()
            .OrderBy(f => f.At > now)
            .ThenByDescending(f => f.At)
            .ToList();
    }

    private BackupResult Run(bool beforeUpdate, Func<bool> needed)
    {
        try
        {
            if (!File.Exists(databasePath))
            {
                return BackupResult.NoDatabase;
            }

            if (!needed())
            {
                return BackupResult.NotNeeded;
            }

            using var mutex = new Mutex(false, lockName);
            if (!Take(mutex))
            {
                Log.Warning(Category, "另一个进程正在备份");
                return BackupResult.Busy;
            }

            try
            {
                // 等锁的时候另一个进程可能已经备份过
                return needed() ? Write(beforeUpdate) : BackupResult.NotNeeded;
            }
            finally
            {
                mutex.ReleaseMutex();
            }
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Warning(Category, "备份失败", e);
            return BackupResult.Failed;
        }
    }

    // 上次拿着锁的进程意外退出时，锁照样归这里
    private static bool Take(Mutex mutex)
    {
        try
        {
            return mutex.WaitOne(LockWait);
        }
        catch (AbandonedMutexException)
        {
            return true;
        }
    }

    // 先写临时文件，检查完整后才改成正式文件名，最后删旧的
    private BackupResult Write(bool beforeUpdate)
    {
        Directory.CreateDirectory(folder);
        DeleteTemp();
        if (_freeSpace(folder) is { } free && free < SizeOf(databasePath) + SizeOf(databasePath + "-wal") + MinFreeBytes)
        {
            Log.Warning(Category, "可用空间不足，已跳过");
            return BackupResult.NoSpace;
        }

        var at = TimeZoneInfo.ConvertTime(time.GetUtcNow(), time.LocalTimeZone);
        var name = $"data-{at.ToString(TimeFormat, Invariant)}-v{version}{(beforeUpdate ? UpdateMark : "")}.db";
        var path = Path.Combine(folder, name);
        var temp = path + TempExtension;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                Copy(temp);
                File.Move(temp, path, overwrite: true);
                break;
            }
            catch (Exception e) when (attempt < RetryWaits.Length && IsTemporary(e))
            {
                DeleteTemp();
                Thread.Sleep(RetryWaits[attempt]);
            }
            catch
            {
                DeleteTemp();
                throw;
            }
        }

        Log.Info(Category, $"已备份到 {name}");
        Trim();
        return BackupResult.Done;
    }

    private static bool IsTemporary(Exception e) =>
        e is SqliteException sqlite ? SqliteFile.IsBusy(sqlite) : e is IOException or UnauthorizedAccessException;

    // 只读打开，不经过 XiyinDatabase，不会改动原来的数据库
    private void Copy(string temp)
    {
        using var source = SqliteFile.Open(databasePath, SqliteOpenMode.ReadOnly);
        using var target = SqliteFile.Open(temp, SqliteOpenMode.ReadWriteCreate);
        source.BackupDatabase(target);

        // 备份只留一个文件，不带 -wal 和 -shm
        SqliteFile.Query(target, "PRAGMA journal_mode = DELETE");
        if (!SqliteFile.IsIntact(target))
        {
            throw new InvalidDataException("备份的内容不完整");
        }
    }

    private void Trim()
    {
        var files = List();
        foreach (var file in files.Where(f => !f.BeforeUpdate).Skip(Keep).Concat(files.Where(f => f.BeforeUpdate).Skip(KeepBeforeUpdate)))
        {
            Delete(file.Path);
        }
    }

    // 上次没写完的，包括 SQLite 自己的临时文件
    private void DeleteTemp()
    {
        foreach (var path in Directory.GetFiles(folder, $"data-*{TempExtension}*"))
        {
            Delete(path);
        }
    }

    private static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning(Category, $"{Path.GetFileName(path)} 未能删除", e);
        }
    }

    private static long SizeOf(string path) => File.Exists(path) ? new FileInfo(path).Length : 0;

    private DatabaseBackupFile? Parse(string path)
    {
        var match = NamePattern().Match(Path.GetFileName(path));
        if (!match.Success
            || !DateTime.TryParseExact(match.Groups[1].Value, TimeFormat, Invariant, DateTimeStyles.None, out var local))
        {
            return null;
        }

        var at = new DateTimeOffset(local, time.LocalTimeZone.GetUtcOffset(local));
        return new DatabaseBackupFile(path, at, match.Groups[2].Value, match.Groups[3].Success);
    }

    // “data-20261230-231500-v0.8.0.db”，更新前的多一个“-update”
    [GeneratedRegex(@"^data-(\d{8}-\d{6})-v(.+?)(-update)?\.db$")]
    private static partial Regex NamePattern();
}

public static class BackupText
{
    public static string Summary(DatabaseBackupFile? latest)
    {
        var at = latest is null ? "暂无" : Time(latest);
        return $"每 7 天和更新后自动备份，仅保存在本机；上次备份：{at}";
    }

    public static string Time(DatabaseBackupFile file) => file.At.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture);

    // 点“立即备份”没有成功时的说明，成功时为空
    public static string Problem(BackupResult result) => result switch
    {
        BackupResult.NoDatabase => "暂无可备份的数据",
        BackupResult.NoSpace => "备份失败，磁盘可用空间不足",
        BackupResult.Busy => "正在备份，请稍后再试",
        BackupResult.Failed => "备份失败，原因已写入日志",
        _ => "",
    };
}
