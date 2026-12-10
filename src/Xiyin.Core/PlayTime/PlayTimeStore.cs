using Xiyin.Core.Storage;

namespace Xiyin.Core.PlayTime;

public interface IPlayTimeStore
{
    void Save(PlaySession session);

    IReadOnlyList<PlaySession> GetAll();
}

public sealed class SqlitePlayTimeStore(XiyinDatabase database) : IPlayTimeStore
{
    public void Save(PlaySession session)
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO play_session
                (process_id, started_at, ended_at, launched_by_xiyin, found_at_startup, finished)
            VALUES ($pid, $start, $end, $byXiyin, $atStartup, $finished)
            ON CONFLICT (process_id, started_at) DO UPDATE SET
                ended_at = max(ended_at, excluded.ended_at),
                launched_by_xiyin = max(launched_by_xiyin, excluded.launched_by_xiyin),
                finished = max(finished, excluded.finished)
            """;
        command.Parameters.AddWithValue("$pid", session.ProcessId);
        command.Parameters.AddWithValue("$start", session.StartedAt.ToUnixTimeSeconds());
        command.Parameters.AddWithValue("$end", session.EndedAt.ToUnixTimeSeconds());
        command.Parameters.AddWithValue("$byXiyin", session.LaunchedByXiyin ? 1 : 0);
        command.Parameters.AddWithValue("$atStartup", session.FoundAtStartup ? 1 : 0);
        command.Parameters.AddWithValue("$finished", session.Finished ? 1 : 0);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<PlaySession> GetAll()
    {
        using var connection = database.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT process_id, started_at, ended_at, launched_by_xiyin, found_at_startup, finished
            FROM play_session
            ORDER BY started_at
            """;

        var sessions = new List<PlaySession>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            sessions.Add(new PlaySession(
                reader.GetInt32(0),
                DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(1)),
                DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(2)),
                reader.GetInt64(3) != 0,
                reader.GetInt64(4) != 0,
                reader.GetInt64(5) != 0));
        }

        return sessions;
    }
}