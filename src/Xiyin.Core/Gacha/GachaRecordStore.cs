using Microsoft.Data.Sqlite;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Gacha;

public interface IGachaRecordStore
{
    int Merge(IReadOnlyCollection<GachaRecord> records);

    IReadOnlyList<GachaRecord> GetAll(string playerId);

    IReadOnlyList<string> GetPlayerIds();

    int DeletePlayer(string playerId);
}

public sealed class SqliteGachaRecordStore(XiyinDatabase database) : IGachaRecordStore
{
    public int Merge(IReadOnlyCollection<GachaRecord> records)
    {
        using var connection = database.OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT OR IGNORE INTO gacha_record
                (player_id, id, pool_type, pulled_at, item_id, name, item_type, rank, count)
            VALUES ($player, $id, $pool, $time, $item, $name, $type, $rank, $count)
            """;

        var player = command.Parameters.Add("$player", SqliteType.Text);
        var id = command.Parameters.Add("$id", SqliteType.Text);
        var pool = command.Parameters.Add("$pool", SqliteType.Integer);
        var time = command.Parameters.Add("$time", SqliteType.Integer);
        var item = command.Parameters.Add("$item", SqliteType.Text);
        var name = command.Parameters.Add("$name", SqliteType.Text);
        var type = command.Parameters.Add("$type", SqliteType.Text);
        var rank = command.Parameters.Add("$rank", SqliteType.Integer);
        var count = command.Parameters.Add("$count", SqliteType.Integer);

        var added = 0;
        foreach (var record in records)
        {
            player.Value = record.PlayerId;
            id.Value = record.Id;
            pool.Value = record.PoolType;
            time.Value = record.Time.ToUnixTimeSeconds();
            item.Value = record.ItemId;
            name.Value = record.Name;
            type.Value = record.ItemType;
            rank.Value = record.Rank;
            count.Value = record.Count;
            added += command.ExecuteNonQuery();
        }

        transaction.Commit();
        return added;
    }

    // 按时间、ID 从旧到新
    public IReadOnlyList<GachaRecord> GetAll(string playerId)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT player_id, id, pool_type, pulled_at, item_id, name, item_type, rank, count
            FROM gacha_record
            WHERE player_id = $player
            ORDER BY pulled_at, id
            """;
        command.Parameters.AddWithValue("$player", playerId);

        var records = new List<GachaRecord>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            records.Add(new GachaRecord(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetInt32(2),
                DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(3)).ToOffset(GachaRecordIds.ServerOffset),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6),
                reader.GetInt32(7),
                reader.GetInt32(8)));
        }

        return records;
    }

    public IReadOnlyList<string> GetPlayerIds()
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT DISTINCT player_id FROM gacha_record ORDER BY player_id";

        var players = new List<string>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            players.Add(reader.GetString(0));
        }

        return players;
    }

    public int DeletePlayer(string playerId)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM gacha_record WHERE player_id = $player";
        command.Parameters.AddWithValue("$player", playerId);
        return command.ExecuteNonQuery();
    }
}