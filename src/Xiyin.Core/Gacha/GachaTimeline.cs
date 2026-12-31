namespace Xiyin.Core.Gacha;

internal sealed class GachaTimelineEntry(GachaRecord record)
{
    public GachaRecord Record { get; } = record;

    // 表格里对应的那一行
    public GachaSheetRow? Row { get; set; }

    // 导入前是第几抽；新增的为 null
    public int? PityBefore { get; init; }

    public bool IsNew => PityBefore is null;
}

// 一个账号在一个卡池的全部记录，补全和合并时用
internal sealed class GachaTimeline
{
    private readonly string _playerId;
    private readonly int _poolType;
    private readonly Dictionary<DateTimeOffset, int> _sequences = [];
    private readonly Dictionary<string, List<GachaTimelineEntry>> _unmatched = new(StringComparer.Ordinal);

    // records 从旧到新
    public GachaTimeline(string playerId, int poolType, IEnumerable<GachaRecord> records)
    {
        _playerId = playerId;
        _poolType = poolType;

        var pity = 0;
        foreach (var record in records)
        {
            var entry = new GachaTimelineEntry(record) { PityBefore = ++pity };
            pity = record.Rank == 5 ? 0 : pity;
            if (record.Source == GachaRecordSource.Official)
            {
                FirstOfficial ??= record.Time;
            }

            Entries.Add(entry);
            _sequences[record.Time] = Math.Max(
                _sequences.GetValueOrDefault(record.Time), GachaRecordIds.SequenceOf(record));
            if (!_unmatched.TryGetValue(record.Name, out var sameName))
            {
                _unmatched[record.Name] = sameName = [];
            }

            sameName.Add(entry);
        }
    }

    public List<GachaTimelineEntry> Entries { get; } = [];

    public DateTimeOffset? FirstOfficial { get; }

    public bool HasCompleted => Entries.Any(e => !e.IsNew && e.Record.Source != GachaRecordSource.Official);

    // 名称相同、时间在表格的精度内相同的算同一条，每条只能对应一行
    public GachaTimelineEntry? TakeMatch(GachaSheetRow row)
    {
        if (!_unmatched.TryGetValue(row.Name, out var sameName))
        {
            return null;
        }

        var index = sameName.FindIndex(e => Truncate(e.Record.Time, row.Precision) == row.Time);
        if (index < 0)
        {
            return null;
        }

        var entry = sameName[index];
        sameName.RemoveAt(index);
        return entry;
    }

    // 接在这一秒已有的记录后面；放不下返回 null
    public GachaRecord? Create(DateTimeOffset time, GachaItem item, GachaRecordSource source)
    {
        var sequence = _sequences.GetValueOrDefault(time) + 1;
        if (sequence > GachaRecordIds.MaxSequence)
        {
            return null;
        }

        _sequences[time] = sequence;
        return new GachaRecord(
            _playerId, GachaRecordIds.ForCompleted(time, _poolType, sequence), _poolType, time,
            item.ItemId, item.Name, item.ItemType, item.Rank, 1, source);
    }

    // 在 start 到 end 这一段的最前面补 count 条，返回补的记录；放不下返回 null
    public IReadOnlyList<GachaRecord>? Fill(int start, int end, int count, GachaItems items, Random random)
    {
        // 放在和前一条不同秒的第一条前面，时间早一秒
        var at = start;
        while (at > 0 && at <= end && Entries[at].Record.Time <= Entries[at - 1].Record.Time)
        {
            at++;
        }

        if (at > end)
        {
            return null;
        }

        var before = 0;
        while (at - before > start && Entries[at - before - 1].Record.Rank == 3)
        {
            before++;
        }

        var after = 0;
        while (at + after < Entries.Count && Entries[at + after].Record.Rank == 3)
        {
            after++;
        }

        var time = Entries[at].Record.Time.AddSeconds(-1);
        var filled = new List<GachaRecord>(count);
        foreach (var item in GachaFiller.Generate(count, before, after, items, random))
        {
            if (Create(time, item, GachaRecordSource.Simulated) is not { } record)
            {
                return null;
            }

            filled.Add(record);
        }

        return filled;
    }

    // 和数据库的顺序相同
    public void Sort() => Entries.Sort((a, b) => Compare(a.Record, b.Record));

    public static int Compare(GachaRecord a, GachaRecord b) =>
        a.Time.CompareTo(b.Time) is not 0 and var byTime ? byTime : string.CompareOrdinal(a.Id, b.Id);

    internal static DateTimeOffset Truncate(DateTimeOffset time, GachaTimePrecision precision) => precision switch
    {
        GachaTimePrecision.Day => time.AddTicks(-time.TimeOfDay.Ticks),
        GachaTimePrecision.Minute => time.AddSeconds(-time.Second),
        _ => time,
    };
}
