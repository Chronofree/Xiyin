using Xiyin.Core.Game;

namespace Xiyin.Core.PlayTime;

// 在已有记录里找同一局：游戏重启后才打开的汐音只看得到新进程，要接到原来那一局上
public static class PlaySessionMatcher
{
    // 没结束的记录每分钟才保存一次，再加上重启的间隔
    private static readonly TimeSpan UnfinishedGap = PlayTimeService.SaveInterval + GameSessionTracker.RestartWait;

    // 找不到时返回 -1
    public static int IndexOf(List<PlaySession> sessions, PlaySession seen)
    {
        var same = sessions.FindIndex(s => s.ProcessId == seen.ProcessId && s.StartedAt == seen.StartedAt);
        return same >= 0 ? same : sessions.FindLastIndex(s => IsContinuedBy(s, seen));
    }

    // 换成已有记录的进程和开始时间；没有时原样返回
    public static PlaySession Identify(List<PlaySession> sessions, PlaySession seen) =>
        IndexOf(sessions, seen) is >= 0 and var index
            ? seen with { ProcessId = sessions[index].ProcessId, StartedAt = sessions[index].StartedAt }
            : seen;

    private static bool IsContinuedBy(PlaySession stored, PlaySession seen) =>
        stored.StartedAt < seen.StartedAt
        && seen.StartedAt - stored.EndedAt <= (stored.Finished ? TimeSpan.Zero : UnfinishedGap);
}
