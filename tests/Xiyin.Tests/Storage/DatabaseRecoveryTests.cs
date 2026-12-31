using Microsoft.Data.Sqlite;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Storage;

public sealed class DatabaseRecoveryTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 30, 23, 15, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new(Start);
    private readonly DatabaseBackup _backup;
    private readonly DatabaseRecovery _recovery;

    public DatabaseRecoveryTests()
    {
        Directory.CreateDirectory(_root);
        _backup = new DatabaseBackup(
            DatabasePath, Path.Combine(_root, "backup"), $@"Local\Xiyin.Tests.{Guid.NewGuid():N}", "0.8.0", _time, _ => null);
        _recovery = new DatabaseRecovery(DatabasePath, _backup, _time);
    }

    private string DatabasePath => Path.Combine(_root, "data.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void 正常的_没有文件的_都不算损坏()
    {
        Assert.False(_recovery.IsDamaged());
        Save("1");
        Assert.False(_recovery.IsDamaged());
    }

    [Fact]
    public void 内容不是数据库_算损坏()
    {
        Save("1");
        Damage(DatabasePath);

        Assert.True(_recovery.IsDamaged());
    }

    [Fact]
    public void 开头正常_中间的页坏了_也能发现()
    {
        Save("1");
        using (var stream = new FileStream(DatabasePath, FileMode.Open, FileAccess.ReadWrite))
        {
            Assert.True(stream.Length > 8192);
            stream.Position = 4096;
            stream.Write(Enumerable.Repeat((byte)0xFF, 4096).ToArray());
        }

        Assert.True(_recovery.IsDamaged());
    }

    [Fact]
    public void 被其他程序占用_不算损坏()
    {
        Save("1");
        using var stream = new FileStream(DatabasePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.False(_recovery.IsDamaged());
    }

    [Fact]
    public void 空文件_有备份时算损坏_没有备份时当作新的()
    {
        File.WriteAllText(DatabasePath, "");
        Assert.False(_recovery.IsDamaged());

        File.Delete(DatabasePath);
        Save("1");
        _backup.RunNow();
        SqliteConnection.ClearAllPools();
        File.WriteAllText(DatabasePath, "");
        Assert.True(_recovery.IsDamaged());
    }

    [Fact]
    public void 恢复后能读到备份的内容_损坏的文件和wal改名保留_备份还在()
    {
        Save("备份时");
        _backup.RunNow();
        Save("备份后");
        Damage(DatabasePath);
        File.WriteAllText(DatabasePath + "-wal", "旧的");
        var backup = _recovery.FindBackup();
        Assert.NotNull(backup);

        _recovery.Restore(backup);

        Assert.False(File.Exists(DatabasePath + "-wal"));
        Assert.False(_recovery.IsDamaged());
        Assert.Equal("备份时", Read());
        Assert.True(File.Exists(backup.Path));
        Assert.True(File.Exists(Path.Combine(_root, "data-damaged-20261230-231500.db")));
        Assert.Equal("旧的", File.ReadAllText(Path.Combine(_root, "data-damaged-20261230-231500.db-wal")));
        Assert.False(File.Exists(DatabasePath + ".restore"));
    }

    [Fact]
    public void 最近的备份也坏了_用再前一份()
    {
        Save("第一份");
        _backup.RunNow();
        Save("第二份");
        _time.Now += TimeSpan.FromDays(7);
        _backup.RunNow();
        Damage(_backup.Latest()!.Path);
        Assert.Equal(Start, _recovery.FindBackup()?.At);

        File.WriteAllText(_backup.List()[1].Path, "");
        Assert.Null(_recovery.FindBackup());
    }

    [Fact]
    public void 没有备份_移走损坏的_打开时新建()
    {
        Save("1");
        Damage(DatabasePath);

        _recovery.Restore(null);

        Assert.False(File.Exists(DatabasePath));
        Assert.Null(Read());
        Assert.Single(Directory.GetFiles(_root, "data-damaged-*.db"));
    }

    [Fact]
    public void 文件被占用_全部放回去()
    {
        Save("1");
        _backup.RunNow();
        Damage(DatabasePath);
        File.WriteAllText(DatabasePath + "-wal", "旧的");
        using (new FileStream(DatabasePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.ThrowsAny<IOException>(() => _recovery.Restore(_recovery.FindBackup()));
        }

        Assert.True(File.Exists(DatabasePath));
        Assert.Equal("旧的", File.ReadAllText(DatabasePath + "-wal"));
        Assert.Empty(Directory.GetFiles(_root, "data-damaged-*"));
        Assert.False(File.Exists(DatabasePath + ".restore"));
    }

    [Fact]
    public void 上次恢复中断_接着完成()
    {
        Save("1");
        SqliteConnection.ClearAllPools();
        File.Move(DatabasePath, DatabasePath + ".restore");

        Assert.False(_recovery.IsDamaged());
        Assert.Equal("1", Read());
    }

    [Fact]
    public void 提示文字_写明备份的时间()
    {
        var backup = new DatabaseBackupFile("", Start, "0.8.0", false);

        Assert.Contains("2026/12/30 23:15 的备份", RecoveryText.Ask(backup));
        Assert.Contains("新建数据文件", RecoveryText.Ask(null));
    }

    // 写完后清空连接池，内容都进入 data.db
    private void Save(string value)
    {
        new SqliteSettingStore(new XiyinDatabase(DatabasePath)).Set("甲", value);
        SqliteConnection.ClearAllPools();
    }

    private string? Read() => new SqliteSettingStore(new XiyinDatabase(DatabasePath)).Get("甲");

    private static void Damage(string path) => File.WriteAllText(path, new string('x', 5000));
}
