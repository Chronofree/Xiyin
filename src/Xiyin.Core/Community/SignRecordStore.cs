using Microsoft.Data.Sqlite;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Community;

public interface ISignRecordStore
{
    int Merge(CommunityRole role, IReadOnlyCollection<SignRecord> records);

    // 从新到旧
    IReadOnlyList<SignRecord> GetAll(string userId, string roleId);

    int DeleteUser(string userId);
}

public sealed class SqliteSignRecordStore(XiyinDatabase database) : ISignRecordStore
{
    public int Merge(CommunityRole role, IReadOnlyCollection<SignRecord> records)
    {
        using var connection = database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT OR IGNORE INTO community_sign_record
                (user_id, role_id, order_code, goods_id, name, count, icon_url, signed_at, type)
            VALUES ($user, $role, $order, $goods, $name, $count, $icon, $time, $type)
            """;
        command.Parameters.AddWithValue("$user", role.UserId);
        command.Parameters.AddWithValue("$role", role.RoleId);
        var order = command.Parameters.Add("$order", SqliteType.Text);
        var goods = command.Parameters.Add("$goods", SqliteType.Text);
        var name = command.Parameters.Add("$name", SqliteType.Text);
        var count = command.Parameters.Add("$count", SqliteType.Integer);
        var icon = command.Parameters.Add("$icon", SqliteType.Text);
        var time = command.Parameters.Add("$time", SqliteType.Integer);
        var type = command.Parameters.Add("$type", SqliteType.Integer);

        var added = 0;
        foreach (var record in records)
        {
            order.Value = record.OrderCode;
            goods.Value = record.GoodsId;
            name.Value = record.Name;
            count.Value = record.Count;
            icon.Value = record.IconUrl;
            time.Value = record.Time.ToUnixTimeSeconds();
            type.Value = record.Type;
            added += command.ExecuteNonQuery();
        }

        transaction.Commit();
        return added;
    }

    public IReadOnlyList<SignRecord> GetAll(string userId, string roleId)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT order_code, goods_id, name, count, icon_url, signed_at, type
            FROM community_sign_record
            WHERE user_id = $user AND role_id = $role
            ORDER BY signed_at DESC, order_code DESC
            """;
        command.Parameters.AddWithValue("$user", userId);
        command.Parameters.AddWithValue("$role", roleId);

        var list = new List<SignRecord>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new SignRecord(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetInt32(3),
                reader.GetString(4),
                DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(5)).ToOffset(SignSchedule.ServerOffset),
                reader.GetInt32(6)));
        }

        return list;
    }

    public int DeleteUser(string userId)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM community_sign_record WHERE user_id = $user";
        command.Parameters.AddWithValue("$user", userId);
        return command.ExecuteNonQuery();
    }
}
