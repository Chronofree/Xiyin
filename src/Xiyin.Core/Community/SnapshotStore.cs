using Xiyin.Core.Storage;

namespace Xiyin.Core.Community;

public static class SnapshotKinds
{
    public const string Daily = "daily";
    public const string Base = "base";
}

public sealed record Snapshot(string Json, DateTimeOffset FetchedAt);

public interface ISnapshotStore
{
    void Save(CommunityRole role, string kind, string json, DateTimeOffset fetchedAt);

    Snapshot? Get(string userId, string roleId, string kind);

    int DeleteUser(string userId);
}

public sealed class SqliteSnapshotStore(XiyinDatabase database) : ISnapshotStore
{
    public void Save(CommunityRole role, string kind, string json, DateTimeOffset fetchedAt)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO community_snapshot (user_id, role_id, kind, fetched_at, json)
            VALUES ($user, $role, $kind, $time, $json)
            ON CONFLICT(user_id, role_id, kind) DO UPDATE SET fetched_at = excluded.fetched_at, json = excluded.json
            """;
        command.Parameters.AddWithValue("$user", role.UserId);
        command.Parameters.AddWithValue("$role", role.RoleId);
        command.Parameters.AddWithValue("$kind", kind);
        command.Parameters.AddWithValue("$time", fetchedAt.ToUnixTimeSeconds());
        command.Parameters.AddWithValue("$json", json);
        command.ExecuteNonQuery();
    }

    public Snapshot? Get(string userId, string roleId, string kind)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT json, fetched_at FROM community_snapshot
            WHERE user_id = $user AND role_id = $role AND kind = $kind
            """;
        command.Parameters.AddWithValue("$user", userId);
        command.Parameters.AddWithValue("$role", roleId);
        command.Parameters.AddWithValue("$kind", kind);
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new Snapshot(reader.GetString(0), DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(1)))
            : null;
    }

    public int DeleteUser(string userId)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM community_snapshot WHERE user_id = $user";
        command.Parameters.AddWithValue("$user", userId);
        return command.ExecuteNonQuery();
    }
}
