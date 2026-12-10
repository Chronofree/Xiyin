namespace Xiyin.Core.PlayTime;

public sealed record PlayTimeSnapshot(
    IReadOnlyList<PlaySession> Sessions,
    PlaySession? Live,
    DateTimeOffset Now,
    TimeZoneInfo Zone)
{
    public bool IsPlaying => Live is not null;

    public DateOnly Today => PlayTimeStats.DayOf(Now, Zone);

    public IReadOnlyDictionary<DateOnly, TimeSpan> Daily() => PlayTimeStats.Daily(Sessions, Zone);

    public PlayTimeSummary Summarize() => PlayTimeStats.Summarize(Sessions, Now, Zone, IsPlaying);
}