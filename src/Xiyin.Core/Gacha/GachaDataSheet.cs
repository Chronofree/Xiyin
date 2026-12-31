using System.Globalization;

namespace Xiyin.Core.Gacha;

// 导出的数据表格（xlsx），内容和 JSON 一样完整，可以再导入
public static class GachaDataSheet
{
    private const int HeaderSearchRows = 20;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly string[] Required =
    [
        GachaSheetReader.Time, GachaSheetReader.Name, GachaSheetReader.Type, GachaSheetReader.Rank, GachaSheetReader.Source,
        GachaSheetReader.Player, GachaSheetReader.ItemId, GachaSheetReader.Count, GachaSheetReader.RecordId,
    ];

    // UID 和记录编号只有数据表格才有；少了一个也算，由读取时说明
    internal static bool HasHeader(IReadOnlyList<(int Line, IReadOnlyList<string> Fields)> rows) => FindHeader(rows) >= 0;

    // 和 JSON 一样，有一条不对就整个文件不导入
    public static GachaExchangeParseResult Parse(byte[] bytes)
    {
        if (XlsxReader.Read(bytes) is not { } rows || FindHeader(rows) is not (>= 0 and var header))
        {
            return Fail("文件已损坏，或者不是导出的数据表格");
        }

        var columns = GachaSheetReader.ColumnsOf(rows[header].Fields);
        var missing = Required.Where(name => !columns.ContainsKey(name)).ToList();
        if (missing.Count > 0)
        {
            return Fail($"缺少列名：{string.Join('、', missing)}");
        }

        var records = new List<GachaRecord>();
        foreach (var (line, fields) in rows.Skip(header + 1).Where(r => r.Fields.Any(f => !string.IsNullOrWhiteSpace(f))))
        {
            var (record, reason) = ParseRecord(Field);
            if (record is null)
            {
                return Fail($"第 {line} 行：{reason}");
            }

            records.Add(record);

            string Field(string column) => columns[column] < fields.Count ? fields[columns[column]].Trim() : "";
        }

        return records.Count == 0
            ? Fail("表格里没有记录")
            : new GachaExchangeParseResult(records
                .GroupBy(r => r.PlayerId)
                .Select(g => new GachaExchangePlayer(g.Key, g.ToList()))
                .ToList());
    }

    private static int FindHeader(IReadOnlyList<(int Line, IReadOnlyList<string> Fields)> rows)
    {
        for (var i = 0; i < Math.Min(rows.Count, HeaderSearchRows); i++)
        {
            var columns = GachaSheetReader.ColumnsOf(rows[i].Fields);
            if ((columns.ContainsKey(GachaSheetReader.RecordId) || columns.ContainsKey(GachaSheetReader.Player))
                && GachaSheetReader.IsHeader(rows[i].Fields))
            {
                return i;
            }
        }

        return -1;
    }

    private static (GachaRecord? Record, string Reason) ParseRecord(Func<string, string> field)
    {
        var player = field(GachaSheetReader.Player);
        var id = field(GachaSheetReader.RecordId);
        if (player.Length == 0 || id.Length == 0)
        {
            return (null, "没有 UID 或记录编号。手动补全请用“补全记录…”里的模板");
        }

        if (ParseSource(field(GachaSheetReader.Source)) is not { } source)
        {
            return (null, "来源应为“官方”“手动”或“模拟”");
        }

        if (id.Length < 14
            || !long.TryParse(id.AsSpan(0, 10), NumberStyles.None, Invariant, out var seconds)
            || !int.TryParse(id.AsSpan(10, 2), NumberStyles.None, Invariant, out var poolType))
        {
            return (null, $"记录编号“{id}”不正确");
        }

        // 表格软件可能去掉秒，所以时间以编号为准，时间一列只用来核对
        var time = DateTimeOffset.FromUnixTimeSeconds(seconds).ToOffset(GachaRecordIds.ServerOffset);
        if (GachaSheetReader.ParseTime(field(GachaSheetReader.Time)) is not { } shown
            || GachaTimeline.Truncate(time, shown.Precision) != shown.Time)
        {
            return (null, "时间和记录编号对不上");
        }

        if (!int.TryParse(field(GachaSheetReader.Rank), NumberStyles.None, Invariant, out var rank) || rank is < 1 or > 5)
        {
            return (null, "星级不是 1 到 5 的整数");
        }

        if (!int.TryParse(field(GachaSheetReader.Count), NumberStyles.None, Invariant, out var count) || count < 1)
        {
            return (null, "数量不是正整数");
        }

        var name = field(GachaSheetReader.Name);
        var itemId = field(GachaSheetReader.ItemId);
        if (name.Length == 0 || itemId.Length == 0)
        {
            return (null, "没有名称或物品编号");
        }

        var record = new GachaRecord(
            player, id, poolType, time, itemId, name, field(GachaSheetReader.Type), rank, count, source);
        return GachaRecordIds.Matches(record) ? (record, "") : (null, $"记录编号“{id}”不正确");
    }

    private static GachaRecordSource? ParseSource(string text)
    {
        foreach (var source in new[] { GachaRecordSource.Manual, GachaRecordSource.Simulated })
        {
            if (text == GachaText.SourceTag(source))
            {
                return source;
            }
        }

        return text == GachaSheetReader.Official ? GachaRecordSource.Official : null;
    }

    private static GachaExchangeParseResult Fail(string detail) =>
        GachaExchangeParseResult.Fail(GachaExchangeError.InvalidSheet, detail: detail);
}
