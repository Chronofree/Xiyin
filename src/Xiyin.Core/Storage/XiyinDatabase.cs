using Microsoft.Data.Sqlite;

namespace Xiyin.Core.Storage;

public sealed class XiyinDatabase
{
    private readonly string _connectionString;

    public XiyinDatabase(string databasePath)
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();
        EnsureCreated();
    }

    public SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private void EnsureCreated()
    {
        using var connection = OpenConnection();
        using (var pragma = connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA journal_mode = WAL;";
            pragma.ExecuteScalar();
        }
        using var create = connection.CreateCommand();
        create.CommandText = """
            CREATE TABLE IF NOT EXISTS setting (
                key   TEXT PRIMARY KEY NOT NULL,
                value TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS play_session (
                id                INTEGER PRIMARY KEY,
                process_id        INTEGER NOT NULL,
                started_at        INTEGER NOT NULL,
                ended_at          INTEGER NOT NULL,
                launched_by_xiyin INTEGER NOT NULL,
                found_at_startup  INTEGER NOT NULL,
                finished          INTEGER NOT NULL,
                UNIQUE (process_id, started_at)
            );
            CREATE TABLE IF NOT EXISTS gacha_record (
                player_id TEXT NOT NULL,
                id        TEXT NOT NULL,
                pool_type INTEGER NOT NULL,
                pulled_at INTEGER NOT NULL,
                item_id   TEXT NOT NULL,
                name      TEXT NOT NULL,
                item_type TEXT NOT NULL,
                rank      INTEGER NOT NULL,
                count     INTEGER NOT NULL,
                source    INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (player_id, id)
            );
            CREATE TABLE IF NOT EXISTS community_user (
                user_id       TEXT PRIMARY KEY NOT NULL,
                credential    BLOB NOT NULL,
                login_expired INTEGER NOT NULL,
                added_at      INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS community_role (
                id        INTEGER PRIMARY KEY,
                user_id   TEXT NOT NULL,
                role_id   TEXT NOT NULL,
                role_name TEXT NOT NULL,
                is_main   INTEGER NOT NULL,
                auto_sign INTEGER NOT NULL,
                UNIQUE (user_id, role_id)
            );
            CREATE TABLE IF NOT EXISTS community_sign_record (
                user_id    TEXT NOT NULL,
                role_id    TEXT NOT NULL,
                order_code TEXT NOT NULL,
                goods_id   TEXT NOT NULL,
                name       TEXT NOT NULL,
                count      INTEGER NOT NULL,
                icon_url   TEXT NOT NULL,
                signed_at  INTEGER NOT NULL,
                type       INTEGER NOT NULL,
                PRIMARY KEY (user_id, role_id, order_code)
            );
            CREATE TABLE IF NOT EXISTS community_snapshot (
                user_id    TEXT NOT NULL,
                role_id    TEXT NOT NULL,
                kind       TEXT NOT NULL,
                fetched_at INTEGER NOT NULL,
                json       TEXT NOT NULL,
                PRIMARY KEY (user_id, role_id, kind)
            );
            CREATE TABLE IF NOT EXISTS community_tower (
                user_id    TEXT NOT NULL,
                role_id    TEXT NOT NULL,
                kind       TEXT NOT NULL,
                end_at     INTEGER NOT NULL,
                fetched_at INTEGER NOT NULL,
                has_record INTEGER NOT NULL,
                json       TEXT NOT NULL,
                PRIMARY KEY (user_id, role_id, kind, end_at)
            );
            CREATE TABLE IF NOT EXISTS community_briefing (
                user_id    TEXT NOT NULL,
                role_id    TEXT NOT NULL,
                kind       TEXT NOT NULL,
                period     INTEGER NOT NULL,
                title      TEXT NOT NULL,
                fetched_at INTEGER NOT NULL,
                closed_at  INTEGER,
                json       TEXT NOT NULL,
                PRIMARY KEY (user_id, role_id, kind, period)
            );
            """;
        create.ExecuteNonQuery();
        AddGachaSource(connection);
    }

    // 0.7 及更早的数据库没有来源列。两个进程可能同时启动，所以在写事务里检查
    private static void AddGachaSource(SqliteConnection connection)
    {
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('gacha_record') WHERE name = 'source'";
        if ((long)command.ExecuteScalar()! == 0)
        {
            command.CommandText = "ALTER TABLE gacha_record ADD COLUMN source INTEGER NOT NULL DEFAULT 0";
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }
}