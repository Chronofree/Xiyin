using Microsoft.Data.Sqlite;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Storage;

public sealed class DatabaseBackupTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 30, 15, 15, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly string _lock = $@"Local\Xiyin.Tests.{Guid.NewGuid():N}";

    private readonly ManualTimeProvider _time = new(Start)
    {
        Zone = TimeZoneInfo.CreateCustomTimeZone("UTC+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8"),
    };

    private long? _free;

    public DatabaseBackupTests() => Directory.CreateDirectory(_root);

    private string DatabasePath => Path.Combine(_root, "data.db");

    private string Folder => Path.Combine(_root, "backup");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void 没有数据库_跳过_不建文件夹()
    {
        Assert.Equal(BackupResult.NoDatabase, Create().RunBeforeOpen());
        Assert.Equal(BackupResult.NoDatabase, Create().RunNow());
        Assert.False(Directory.Exists(Folder));
        Assert.Null(Create().Latest());
    }

    [Fact]
    public void 文件名写本地时间和版本_内容和原来的一样_只有一个文件()
    {
        Settings().Set("甲", "1");

        Assert.Equal(BackupResult.Done, Create().RunNow());

        var file = Path.Combine(Folder, "data-20261230-231500-v0.8.0.db");
        Assert.Equal(file, Assert.Single(Directory.GetFiles(Folder)));
        Assert.Equal(new DatabaseBackupFile(file, Start, "0.8.0", BeforeUpdate: false), Create().Latest());
        Assert.Equal("1", new SqliteSettingStore(new XiyinDatabase(file)).Get("甲"));
    }

    [Fact]
    public void 文件暂时被占用_稍后重试成功()
    {
        Settings().Set("甲", "1");
        Directory.CreateDirectory(Folder);
        var file = Path.Combine(Folder, "data-20261230-231500-v0.8.0.db");
        var occupied = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None);
        var release = new Thread(() =>
        {
            Thread.Sleep(200);
            occupied.Dispose();
        });
        release.Start();

        Assert.Equal(BackupResult.Done, Create().RunNow());

        release.Join();
        Assert.Equal(file, Assert.Single(Directory.GetFiles(Folder)));
    }

    [Fact]
    public void 更新后第一次启动才备份_同一版本不重复()
    {
        Settings().Set("甲", "1");

        Assert.Equal(BackupResult.Done, Create("0.8.0").RunBeforeOpen());
        Assert.Equal(BackupResult.NotNeeded, Create("0.8.0").RunBeforeOpen());

        _time.Now += TimeSpan.FromHours(1);
        Assert.Equal(BackupResult.Done, Create("0.8.1-beta").RunBeforeOpen());
        var latest = Create().Latest();
        Assert.Equal("0.8.1-beta", latest?.Version);
        Assert.True(latest?.BeforeUpdate);
    }

    [Fact]
    public void 备份时不改原来的表结构()
    {
        Execute(DatabasePath, "CREATE TABLE old_table (id INTEGER); INSERT INTO old_table VALUES (7)");

        Assert.Equal(BackupResult.Done, Create().RunBeforeOpen());

        Assert.Equal(1L, Scalar(DatabasePath, "SELECT COUNT(*) FROM sqlite_master"));
        Assert.Equal(7L, Scalar(Create().Latest()!.Path, "SELECT id FROM old_table"));
    }

    [Fact]
    public void 每7天一次_更新前的也算()
    {
        Settings().Set("甲", "1");
        Create().RunBeforeOpen();

        _time.Now = Start + DatabaseBackup.Interval - TimeSpan.FromMinutes(1);
        Assert.Equal(BackupResult.NotNeeded, Create().RunIfDue());
        _time.Now = Start + DatabaseBackup.Interval;
        Assert.Equal(BackupResult.Done, Create().RunIfDue());
        Assert.Equal(BackupResult.NotNeeded, Create().RunIfDue());
    }

    [Fact]
    public void 系统时间调回去过_照常备份_不会一直重复()
    {
        Settings().Set("甲", "1");
        _time.Now = Start.AddYears(1);
        Create().RunNow();

        _time.Now = Start;
        Assert.Equal(BackupResult.Done, Create().RunIfDue());
        Assert.Equal(BackupResult.NotNeeded, Create().RunIfDue());
        Assert.Equal(Start, Create().Latest()?.At);
    }

    [Fact]
    public void 保留最近3份_更新前的另外保留1份()
    {
        Settings().Set("甲", "1");
        Create("0.8.0").RunBeforeOpen();
        for (var i = 1; i <= 5; i++)
        {
            _time.Now = Start.AddDays(i);
            Assert.Equal(BackupResult.Done, Create("0.8.0").RunNow());
        }

        var files = Create().List();
        Assert.Equal([Start.AddDays(5), Start.AddDays(4), Start.AddDays(3), Start], files.Select(f => f.At));

        _time.Now = Start.AddDays(6);
        Create("0.9.0").RunBeforeOpen();
        var update = Assert.Single(Create().List(), f => f.BeforeUpdate);
        Assert.Equal("0.9.0", update.Version);
        Assert.Equal(4, Create().List().Count);
    }

    [Fact]
    public void 正在写入时备份_只包含已经提交的()
    {
        Settings().Set("甲", "1");
        using var connection = new SqliteConnection($"Data Source={DatabasePath}");
        connection.Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE setting SET value = '2'";
        command.ExecuteNonQuery();

        Assert.Equal(BackupResult.Done, Create().RunNow());
        transaction.Commit();

        Assert.Equal("1", Scalar(Create().Latest()!.Path, "SELECT value FROM setting"));
        Assert.Equal("2", Settings().Get("甲"));
    }

    [Fact]
    public void 数据库损坏_备份失败_原来的备份保留_不留临时文件()
    {
        Settings().Set("甲", "1");
        Create().RunNow();
        SqliteConnection.ClearAllPools();
        File.WriteAllText(DatabasePath, new string('x', 5000));
        File.Delete(DatabasePath + "-wal");
        File.Delete(DatabasePath + "-shm");

        _time.Now += TimeSpan.FromDays(8);
        Assert.Equal(BackupResult.Failed, Create().RunIfDue());
        Assert.Equal(Start, Create().Latest()?.At);
        Assert.Single(Directory.GetFiles(Folder));
    }

    [Fact]
    public void 上次没写完的临时文件_下次清掉_不当成备份()
    {
        Settings().Set("甲", "1");
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, "data-20261229-120000-v0.8.0.db.tmp"), "");
        File.WriteAllText(Path.Combine(Folder, "data-20261229-120000-v0.8.0.db.tmp-journal"), "");
        File.WriteAllText(Path.Combine(Folder, "用户自己放的.db"), "");

        Assert.Null(Create().Latest());
        Assert.Equal(BackupResult.Done, Create().RunNow());
        Assert.Equal(2, Directory.GetFiles(Folder).Length);
    }

    [Fact]
    public void 可用空间不足_跳过()
    {
        Settings().Set("甲", "1");
        _free = DatabaseBackup.MinFreeBytes;
        Assert.Equal(BackupResult.NoSpace, Create().RunNow());
        Assert.Empty(Directory.GetFiles(Folder));

        _free = DatabaseBackup.MinFreeBytes * 2;
        Assert.Equal(BackupResult.Done, Create().RunNow());
    }

    [Fact]
    public async Task 两边同时启动_只备份一次()
    {
        Settings().Set("甲", "1");

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => Create().RunBeforeOpen())));

        Assert.Single(results, r => r == BackupResult.Done);
        Assert.Equal(3, results.Count(r => r == BackupResult.NotNeeded));
        Assert.Single(Directory.GetFiles(Folder));
    }

    [Fact]
    public void 说明文字()
    {
        Assert.EndsWith("上次备份：暂无", BackupText.Summary(null));
        Assert.EndsWith("上次备份：2026/12/30 23:15", BackupText.Summary(new DatabaseBackupFile("", Start.ToOffset(TimeSpan.FromHours(8)), "0.8.0", false)));
        Assert.Equal("", BackupText.Problem(BackupResult.Done));
        Assert.Contains("空间不足", BackupText.Problem(BackupResult.NoSpace));
    }

    private DatabaseBackup Create(string version = "0.8.0") => new(DatabasePath, Folder, _lock, version, _time, _ => _free);

    private SqliteSettingStore Settings() => new(new XiyinDatabase(DatabasePath));

    private static void Execute(string path, string sql) => Scalar(path, sql);

    private static object? Scalar(string path, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={path}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
