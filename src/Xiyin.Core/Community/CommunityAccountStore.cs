using Microsoft.Data.Sqlite;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Community;

public sealed record CommunityAccount(
    long Id,
    string UserId,
    string RoleId,
    string RoleName,
    bool IsMain,
    bool AutoSign,
    bool LoginExpired,
    DateTimeOffset AddedAt);

public sealed record CommunityRole(string UserId, string RoleId, string RoleName);

public enum SaveLoginResult
{
    Added,

    Updated,

    TooManyAccounts,
}

public interface ICommunityAccountStore
{
    IReadOnlyList<CommunityAccount> GetAll();

    SaveLoginResult SaveLogin(IReadOnlyList<CommunityRole> roles, CommunityCredential credential, DateTimeOffset now);

    CommunityCredential? GetCredential(string userId);

    void MarkLoginExpired(string userId);

    void SetAutoSign(long accountId, bool enabled);

    void SetMain(long accountId);

    int RemoveUser(string userId);
}

public sealed class SqliteCommunityAccountStore(XiyinDatabase database, ICredentialProtector protector) : ICommunityAccountStore
{
    public const int MaxAccounts = 9;

    public IReadOnlyList<CommunityAccount> GetAll()
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT r.id, r.user_id, r.role_id, r.role_name, r.is_main, r.auto_sign, u.login_expired, u.added_at
            FROM community_role r JOIN community_user u ON u.user_id = r.user_id
            ORDER BY r.is_main DESC, u.added_at, r.id
            """;

        var list = new List<CommunityAccount>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new CommunityAccount(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetInt64(4) != 0,
                reader.GetInt64(5) != 0,
                reader.GetInt64(6) != 0,
                DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(7))));
        }

        return list;
    }

    public SaveLoginResult SaveLogin(IReadOnlyList<CommunityRole> roles, CommunityCredential credential, DateTimeOffset now)
    {
        if (roles.Count == 0 || roles.Any(r => r.UserId != roles[0].UserId))
        {
            throw new ArgumentException("需要同一个账号的至少一个角色", nameof(roles));
        }

        var userId = roles[0].UserId;
        using var connection = database.OpenConnection();
        using var transaction = connection.BeginTransaction();

        var exists = Scalar(connection, transaction, "SELECT COUNT(*) FROM community_user WHERE user_id = $user", userId) > 0;
        if (!exists && Scalar(connection, transaction, "SELECT COUNT(*) FROM community_user", null) >= MaxAccounts)
        {
            return SaveLoginResult.TooManyAccounts;
        }

        using (var user = connection.CreateCommand())
        {
            user.Transaction = transaction;
            user.CommandText = """
                INSERT INTO community_user (user_id, credential, login_expired, added_at)
                VALUES ($user, $credential, 0, $now)
                ON CONFLICT(user_id) DO UPDATE SET credential = excluded.credential, login_expired = 0
                """;
            user.Parameters.AddWithValue("$user", userId);
            user.Parameters.Add("$credential", SqliteType.Blob).Value = protector.Protect(credential);
            user.Parameters.AddWithValue("$now", now.ToUnixTimeSeconds());
            user.ExecuteNonQuery();
        }

        using (var role = connection.CreateCommand())
        {
            role.Transaction = transaction;
            role.CommandText = """
                INSERT INTO community_role (user_id, role_id, role_name, is_main, auto_sign)
                VALUES ($user, $role, $name, 0, 1)
                ON CONFLICT(user_id, role_id) DO UPDATE SET role_name = excluded.role_name
                """;
            var userParam = role.Parameters.Add("$user", SqliteType.Text);
            var roleParam = role.Parameters.Add("$role", SqliteType.Text);
            var nameParam = role.Parameters.Add("$name", SqliteType.Text);
            foreach (var r in roles)
            {
                userParam.Value = r.UserId;
                roleParam.Value = r.RoleId;
                nameParam.Value = r.RoleName;
                role.ExecuteNonQuery();
            }
        }

        EnsureMain(connection, transaction);
        transaction.Commit();
        return exists ? SaveLoginResult.Updated : SaveLoginResult.Added;
    }

    public CommunityCredential? GetCredential(string userId)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT credential FROM community_user WHERE user_id = $user";
        command.Parameters.AddWithValue("$user", userId);
        return command.ExecuteScalar() is byte[] data ? protector.Unprotect(data) : null;
    }

    public void MarkLoginExpired(string userId) =>
        Execute("UPDATE community_user SET login_expired = 1 WHERE user_id = $value", userId);

    public void SetAutoSign(long accountId, bool enabled)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE community_role SET auto_sign = $on WHERE id = $id";
        command.Parameters.AddWithValue("$on", enabled ? 1 : 0);
        command.Parameters.AddWithValue("$id", accountId);
        command.ExecuteNonQuery();
    }

    public void SetMain(long accountId)
    {
        using var connection = database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE community_role SET is_main = CASE WHEN id = $id THEN 1 ELSE 0 END
            WHERE EXISTS (SELECT 1 FROM community_role WHERE id = $id)
            """;
        command.Parameters.AddWithValue("$id", accountId);
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    public int RemoveUser(string userId)
    {
        using var connection = database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "DELETE FROM community_role WHERE user_id = $user";
        command.Parameters.AddWithValue("$user", userId);
        var removed = command.ExecuteNonQuery();
        command.CommandText = "DELETE FROM community_user WHERE user_id = $user";
        command.ExecuteNonQuery();
        EnsureMain(connection, transaction);
        transaction.Commit();
        return removed;
    }

    // 没有主账号时补一个
    private static void EnsureMain(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE community_role SET is_main = 1
            WHERE NOT EXISTS (SELECT 1 FROM community_role WHERE is_main = 1)
              AND id = (SELECT r.id FROM community_role r JOIN community_user u ON u.user_id = r.user_id
                        ORDER BY u.added_at, r.id LIMIT 1)
            """;
        command.ExecuteNonQuery();
    }

    private static long Scalar(SqliteConnection connection, SqliteTransaction transaction, string sql, string? userId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        if (userId is not null)
        {
            command.Parameters.AddWithValue("$user", userId);
        }

        return (long)command.ExecuteScalar()!;
    }

    private void Execute(string sql, string value)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }
}
