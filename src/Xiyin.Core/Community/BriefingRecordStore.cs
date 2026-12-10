using Xiyin.Core.Storage;

namespace Xiyin.Core.Community;

// ClosedAt：第一次看到这一期已经不是最新一期的时间；更早结束的期数记为 Unix 0
public sealed record BriefingRecord(
    BriefingKind Kind,
    int Index,
    string Title,
    DateTimeOffset FetchedAt,
    DateTimeOffset? ClosedAt,
    string Json)
{
    // 数据统计到昨天、每天 6 点更新：结束 6 小时以后取到的才算最终结果
    public static readonly TimeSpan SettleDelay = TimeSpan.FromHours(6);

    public bool Final => ClosedAt is { } closed && FetchedAt >= closed + SettleDelay;
}

public interface IBriefingRecordStore
{
    // 同一期只留最新一份
    void Save(CommunityRole role, BriefingRecord record);

    BriefingRecord? Get(string userId, string roleId, BriefingKind kind, int index);

    // 从新到旧
    IReadOnlyList<BriefingRecord> GetAll(string userId, string roleId, BriefingKind kind);

    DateTimeOffset? GetLastFetched(string userId, string roleId);

    int DeleteUser(string userId);
}

public sealed class SqliteBriefingRecordStore(XiyinDatabase database) : IBriefingRecordStore
{
    public void Save(CommunityRole role, BriefingRecord record)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO community_briefing (user_id, role_id, kind, period, title, fetched_at, closed_at, json)
            VALUES ($user, $role, $kind, $period, $title, $time, $closed, $json)
            ON CONFLICT(user_id, role_id, kind, period) DO UPDATE SET
                title = excluded.title, fetched_at = excluded.fetched_at, closed_at = excluded.closed_at, json = excluded.json
            """;
        command.Parameters.AddWithValue("$user", role.UserId);
        command.Parameters.AddWithValue("$role", role.RoleId);
        command.Parameters.AddWithValue("$kind", BriefingKinds.Key(record.Kind));
        command.Parameters.AddWithValue("$period", record.Index);
        command.Parameters.AddWithValue("$title", record.Title);
        command.Parameters.AddWithValue("$time", record.FetchedAt.ToUnixTimeSeconds());
        command.Parameters.AddWithValue("$closed", record.ClosedAt is { } closed ? (object)closed.ToUnixTimeSeconds() : DBNull.Value);
        command.Parameters.AddWithValue("$json", record.Json);
        command.ExecuteNonQuery();
    }

    public BriefingRecord? Get(string userId, string roleId, BriefingKind kind, int index) =>
        Query(userId, roleId, kind, index).FirstOrDefault();

    public IReadOnlyList<BriefingRecord> GetAll(string userId, string roleId, BriefingKind kind) =>
        Query(userId, roleId, kind, index: null);

    public DateTimeOffset? GetLastFetched(string userId, string roleId)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT MAX(fetched_at) FROM community_briefing WHERE user_id = $user AND role_id = $role";
        command.Parameters.AddWithValue("$user", userId);
        command.Parameters.AddWithValue("$role", roleId);
        return command.ExecuteScalar() is long seconds ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;
    }

    public int DeleteUser(string userId)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM community_briefing WHERE user_id = $user";
        command.Parameters.AddWithValue("$user", userId);
        return command.ExecuteNonQuery();
    }

    private List<BriefingRecord> Query(string userId, string roleId, BriefingKind kind, int? index)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT period, title, fetched_at, closed_at, json FROM community_briefing
            WHERE user_id = $user AND role_id = $role AND kind = $kind AND ($period IS NULL OR period = $period)
            ORDER BY period DESC
            """;
        command.Parameters.AddWithValue("$user", userId);
        command.Parameters.AddWithValue("$role", roleId);
        command.Parameters.AddWithValue("$kind", BriefingKinds.Key(kind));
        command.Parameters.AddWithValue("$period", index is { } value ? (object)value : DBNull.Value);

        var list = new List<BriefingRecord>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new BriefingRecord(
                kind,
                reader.GetInt32(0),
                reader.GetString(1),
                DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(2)),
                reader.IsDBNull(3) ? null : DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(3)),
                reader.GetString(4)));
        }

        return list;
    }
}
