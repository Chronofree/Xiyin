namespace Xiyin.Core.PlayTime;

public sealed record TimelineSegment(
    double Start,
    double Length,
    TimeSpan Duration,
    PlaySession Session,
    bool IsLive);

public sealed record TimelineRow(
    DateOnly Day,
    IReadOnlyList<TimelineSegment> Segments,
    TimeSpan Total,
    bool IsToday,
    bool IsFuture,
    bool IsSelected,
    double? NowPosition);

public static class PlayTimeTimeline
{
    public static IReadOnlyList<TimelineRow> Build(
        PlayTimeSnapshot snapshot,
        DateOnly first,
        DateOnly? selected = null,
        int days = 7)
    {
        var zone = snapshot.Zone;
        var segments = new Dictionary<DateOnly, List<TimelineSegment>>();
        for (var i = 0; i < days; i++)
        {
            segments[first.AddDays(i)] = [];
        }

        foreach (var session in snapshot.Sessions)
        {
            if (session.Duration < PlayTimeStats.MinimumSession)
            {
                continue;
            }

            var isLive = session == snapshot.Live;
            var start = session.StartedAt;
            while (start < session.EndedAt)
            {
                var day = PlayTimeStats.DayOf(start, zone);
                var dayStart = PlayTimeStats.StartOf(day, zone);
                var dayEnd = PlayTimeStats.StartOf(day.AddDays(1), zone);
                var end = dayEnd < session.EndedAt ? dayEnd : session.EndedAt;

                if (segments.TryGetValue(day, out var list))
                {
                    var dayLength = (dayEnd - dayStart).TotalSeconds;
                    list.Add(new TimelineSegment(
                        (start - dayStart).TotalSeconds / dayLength,
                        (end - start).TotalSeconds / dayLength,
                        end - start,
                        session,
                        isLive));
                }

                start = end;
            }
        }

        var today = snapshot.Today;
        var rows = new List<TimelineRow>(days);
        for (var i = 0; i < days; i++)
        {
            var day = first.AddDays(i);
            var list = segments[day].OrderBy(s => s.Start).ToList();
            var total = list.Aggregate(TimeSpan.Zero, (sum, s) => sum + s.Duration);

            double? now = null;
            if (day == today)
            {
                var dayStart = PlayTimeStats.StartOf(day, zone);
                var dayLength = (PlayTimeStats.StartOf(day.AddDays(1), zone) - dayStart).TotalSeconds;
                now = (snapshot.Now - dayStart).TotalSeconds / dayLength;
            }

            rows.Add(new TimelineRow(day, list, total, day == today, day > today, day == selected, now));
        }

        return rows;
    }
}