namespace Xiyin.Core.PlayTime;

// 一次游玩；时间精确到秒
public sealed record PlaySession(
    int ProcessId,
    DateTimeOffset StartedAt,
    DateTimeOffset EndedAt,
    bool LaunchedByXiyin,
    bool FoundAtStartup,
    bool Finished)
{
    public TimeSpan Duration => EndedAt - StartedAt;
}