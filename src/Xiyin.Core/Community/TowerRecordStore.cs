using Xiyin.Core.Storage;

namespace Xiyin.Core.Community;

public sealed record TowerPeriod(TowerKind Kind, DateTimeOffset EndAt, DateTimeOffset FetchedAt, bool HasRecord);

public sealed record TowerRecord(TowerKind Kind, DateTimeOffset EndAt, DateTimeOffset FetchedAt, bool HasRecord, string Json);

public interface ITowerRecordStore
{
    // 同一期只留最新一份
    void Save(CommunityRole role, TowerKind kind, DateTimeOffset endAt, DateTimeOffset fetchedAt, bool hasRecord, string json);

    // 结束时间从晚到早
    IReadOnlyList<TowerPeriod> GetPeriods(string userId, string roleId, TowerKind kind);

    TowerRecord? Get(string userId, string roleId, TowerKind kind, DateTimeOffset endAt);

    // 三种里最近一次取到的时间
    DateTimeOffset? GetLastFetched(string userId, string roleId);

    int DeleteUser(string userId);
}

public sealed class SqliteTowerRecordStore(XiyinDatabase database) : ITowerRecordStore
{
    public void Save(CommunityRole role, TowerKind kind, DateTimeOffset endAt, DateTimeOffset fetchedAt, bool hasRecord, string json)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO community_tower (user_id, role_id, kind, end_at, fetched_at, has_record, json)
            VALUES ($user, $role, $kind, $end, $time, $has, $json)
            ON CONFLICT(user_id, role_id, kind, end_at) DO UPDATE SET
                fetched_at = excluded.fetched_at, has_record = excluded.has_record, json = excluded.json
            """;
        command.Parameters.AddWithValue("$user", role.UserId);
        command.Parameters.AddWithValue("$role", role.RoleId);
        command.Parameters.AddWithValue("$kind", TowerKinds.Key(kind));
        command.Parameters.AddWithValue("$end", endAt.ToUnixTimeSeconds());
        command.Parameters.AddWithValue("$time", fetchedAt.ToUnixTimeSeconds());
        command.Parameters.AddWithValue("$has", hasRecord ? 1 : 0);
        command.Parameters.AddWithValue("$json", json);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<TowerPeriod> GetPeriods(string userId, string roleId, TowerKind kind)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT end_at, fetched_at, has_record FROM community_tower
            WHERE user_id = $user AND role_id = $role AND kind = $kind
            ORDER BY end_at DESC
            """;
        command.Parameters.AddWithValue("$user", userId);
        command.Parameters.AddWithValue("$role", roleId);
        command.Parameters.AddWithValue("$kind", TowerKinds.Key(kind));

        var list = new List<TowerPeriod>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new TowerPeriod(
                kind,
                DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(0)),
                DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(1)),
                reader.GetInt64(2) != 0));
        }

        return list;
    }

    public TowerRecord? Get(string userId, string roleId, TowerKind kind, DateTimeOffset endAt)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT fetched_at, has_record, json FROM community_tower
            WHERE user_id = $user AND role_id = $role AND kind = $kind AND end_at = $end
            """;
        command.Parameters.AddWithValue("$user", userId);
        command.Parameters.AddWithValue("$role", roleId);
        command.Parameters.AddWithValue("$kind", TowerKinds.Key(kind));
        command.Parameters.AddWithValue("$end", endAt.ToUnixTimeSeconds());
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new TowerRecord(
                kind,
                DateTimeOffset.FromUnixTimeSeconds(endAt.ToUnixTimeSeconds()),
                DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(0)),
                reader.GetInt64(1) != 0,
                reader.GetString(2))
            : null;
    }

    public DateTimeOffset? GetLastFetched(string userId, string roleId)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT MAX(fetched_at) FROM community_tower WHERE user_id = $user AND role_id = $role";
        command.Parameters.AddWithValue("$user", userId);
        command.Parameters.AddWithValue("$role", roleId);
        return command.ExecuteScalar() is long seconds ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;
    }

    public int DeleteUser(string userId)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM community_tower WHERE user_id = $user";
        command.Parameters.AddWithValue("$user", userId);
        return command.ExecuteNonQuery();
    }
}
