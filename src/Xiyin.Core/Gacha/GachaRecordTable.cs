namespace Xiyin.Core.Gacha;

public sealed record GachaRecordRow(GachaRecord Record, int Pity);

public sealed record GachaRecordFilter(int? PoolType, bool FiveStar, bool FourStar, bool ThreeStar)
{
    public static readonly GachaRecordFilter All = new(null, true, true, true);

    // 记录表默认：只列 5 星和 4 星
    public static readonly GachaRecordFilter Default = new(null, true, true, false);

    public bool Matches(GachaRecord record) =>
        (PoolType is null || record.PoolType == PoolType)
        && record.Rank switch
        {
            >= 5 => FiveStar,
            4 => FourStar,
            _ => ThreeStar,
        };
}

public static class GachaRecordTable
{
    public static IReadOnlyList<GachaRecordRow> Build(IReadOnlyList<GachaRecord> records)
    {
        var since = new Dictionary<int, int>();
        var rows = new GachaRecordRow[records.Count];

        for (var i = 0; i < records.Count; i++)
        {
            var record = records[i];
            var pity = since.GetValueOrDefault(record.PoolType) + 1;
            since[record.PoolType] = record.Rank >= 5 ? 0 : pity;
            rows[records.Count - 1 - i] = new GachaRecordRow(record, pity);
        }

        return rows;
    }

    public static IReadOnlyList<GachaRecordRow> Filter(IReadOnlyList<GachaRecordRow> rows, GachaRecordFilter filter) =>
        rows.Where(r => filter.Matches(r.Record)).ToList();
}