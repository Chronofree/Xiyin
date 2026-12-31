namespace Xiyin.Core.Community;

// 简报和上一期比较：官方没给百分比时，用本机保存的上一期计算
public static class BriefingComparison
{
    // 紧挨着的上一期；本机没有，或保存的不是最终结果时为 null
    public static BriefingRecord? Previous(IReadOnlyList<BriefingRecord> records, BriefingRecord record) =>
        records.FirstOrDefault(r => r.Kind == record.Kind && r.Final && IsNext(record.Kind, r.Index, record.Index));

    // 编号：周 202647、月 202611、版本 30800
    public static bool IsNext(BriefingKind kind, int previous, int current)
    {
        var scale = kind == BriefingKind.Version ? 10000 : 100;
        var step = kind == BriefingKind.Version ? 100 : 1;
        var (previousMajor, previousMinor) = (previous / scale, previous % scale);
        var (major, minor) = (current / scale, current % scale);
        if (major == previousMajor)
        {
            return minor == previousMinor + step;
        }

        // 跨年或跨大版本
        return major == previousMajor + 1 && kind switch
        {
            BriefingKind.Week => minor == 1 && previousMinor >= 52,
            BriefingKind.Month => minor == 1 && previousMinor == 12,
            _ => minor == 0,
        };
    }

    // previousTotal：上一期的总数，没有时为 null
    public static string Text(BriefingRecord record, BriefingResource resource, long? previousTotal)
    {
        if (record.ClosedAt is not null && resource.Increase.Length > 0)
        {
            return BriefingText.Increase(resource.Increase);
        }

        if (previousTotal is not { } previous)
        {
            return "没有上期数据";
        }

        // 进行中的一期还没结束，算百分比没有意义；上期为 0 时算不出百分比
        if (record.ClosedAt is null || (previous == 0 && resource.Total != 0))
        {
            return $"上期 {BriefingText.Number(previous)}";
        }

        return resource.Total == previous
            ? "和上期相同"
            : BriefingText.Increase(BriefingText.ChangePercent(resource.Total, previous));
    }
}
