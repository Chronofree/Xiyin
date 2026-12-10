using Xiyin.Core.PlayTime;

namespace Xiyin.Tests.Fakes;

// 按与 SqlitePlayTimeStore 相同的规则合并同一次游玩
public sealed class InMemoryPlayTimeStore : IPlayTimeStore
{
    public List<PlaySession> Sessions { get; } = [];

    public void Save(PlaySession session)
    {
        var index = Sessions.FindIndex(s => s.ProcessId == session.ProcessId && s.StartedAt == session.StartedAt);
        if (index < 0)
        {
            Sessions.Add(session);
            return;
        }

        var old = Sessions[index];
        Sessions[index] = old with
        {
            EndedAt = old.EndedAt > session.EndedAt ? old.EndedAt : session.EndedAt,
            LaunchedByXiyin = old.LaunchedByXiyin || session.LaunchedByXiyin,
            Finished = old.Finished || session.Finished,
        };
    }

    public IReadOnlyList<PlaySession> GetAll() => [.. Sessions];
}