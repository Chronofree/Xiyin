using Microsoft.Data.Sqlite;

namespace Xiyin.Core.Storage;

// 直接打开数据库文件，不建表也不改表结构；备份和恢复用
internal static class SqliteFile
{
    // 数据库文件损坏、不是数据库；被占用、没有权限、读写失败都不算
    private const int Corrupt = 11;
    private const int NotADatabase = 26;

    // 另一个连接正在关闭或写入，等一下就好
    private const int Busy = 5;
    private const int Locked = 6;
    private const int CannotOpen = 14;

    // 不用连接池，关闭后立即释放文件
    public static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    public static string? Query(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar() as string;
    }

    public static bool IsIntact(SqliteConnection connection) => Query(connection, "PRAGMA integrity_check(1)") == "ok";

    // 比完整检查快，不核对索引
    public static bool IsQuickIntact(SqliteConnection connection) => Query(connection, "PRAGMA quick_check(1)") == "ok";

    public static bool IsBusy(SqliteException e) => e.SqliteErrorCode is Busy or Locked or CannotOpen;

    public static bool IsDamage(SqliteException e) => e.SqliteErrorCode is Corrupt or NotADatabase;
}
