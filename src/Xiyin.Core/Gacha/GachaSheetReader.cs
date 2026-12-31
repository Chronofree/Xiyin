using System.Globalization;
using System.Text;

namespace Xiyin.Core.Gacha;

// 表格里的时间精确到哪里：手动填的可能没有秒，或者只有日期
public enum GachaTimePrecision
{
    Second,

    Minute,

    Day,
}

// Pity：“第几抽”，没填时为 null；IsOfficial：来源写的是“官方”
public sealed record GachaSheetRow(
    int Line,
    DateTimeOffset Time,
    GachaTimePrecision Precision,
    GachaPool Pool,
    string Name,
    string ItemType,
    int Rank,
    int? Pity,
    bool IsOfficial);

// 需要用户修改或核对的地方；Line 为 0 时和具体哪一行无关
public sealed record GachaSheetProblem(int Line, string Text);

public sealed record GachaSheetReadResult(IReadOnlyList<GachaSheetRow> Rows, IReadOnlyList<GachaSheetProblem> Problems);

// 读取填好的补全模板
public static class GachaSheetReader
{
    public const string Time = "时间";
    public const string Pool = "卡池";
    public const string Name = "名称";
    public const string Type = "类型";
    public const string Rank = "星级";
    public const string Pity = "第几抽";
    public const string Source = "来源";

    public const string Official = "官方";

    // 只有导出的数据表格有这几列
    public const string Player = "UID";
    public const string ItemId = "物品编号";
    public const string Count = "数量";
    public const string RecordId = "记录编号";

    internal const string OldFormat = "这是旧版的 xls 文件，或者设置了密码。请在表格软件里另存为不加密的 xlsx，再选择新的文件";
    internal const string Damaged = "文件已损坏，或者不是 xlsx 表格";

    // 说明行，不导入
    public const char NotePrefix = '#';

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly string[] Required = [Time, Pool, Name, Rank];

    private static readonly (GachaTimePrecision Precision, string[] Formats)[] TimeFormats =
    [
        (GachaTimePrecision.Second, ["yyyy-M-d H:m:s", "yyyy/M/d H:m:s"]),
        (GachaTimePrecision.Minute, ["yyyy-M-d H:m", "yyyy/M/d H:m"]),
        (GachaTimePrecision.Day, ["yyyy-M-d", "yyyy/M/d", "yyyy.M.d", "yyyy年M月d日", "yyyyMMdd"]),
    ];

    // 每一行的问题都列出来，方便一次改完。标为“模拟”的行跳过，导入时重新补齐
    public static GachaSheetReadResult Read(byte[] bytes, GachaCatalog catalog)
    {
        if (IsOldFormat(bytes))
        {
            return Fail(0, OldFormat);
        }

        if (XlsxReader.Read(bytes) is not { } all)
        {
            return Fail(0, Damaged);
        }

        var lines = ContentRows(all).ToList();
        if (lines.Count == 0)
        {
            return Fail(0, "表格是空的");
        }

        var columns = ColumnsOf(lines[0].Fields);
        var missing = Required.Where(name => !columns.ContainsKey(name)).ToList();
        if (missing.Count > 0)
        {
            return Fail(lines[0].Line, $"缺少列名：{string.Join('、', missing)}。请保留模板里的列名，并确认填写的是第一个工作表");
        }

        var rows = new List<GachaSheetRow>();
        var problems = new List<GachaSheetProblem>();
        foreach (var (line, fields) in lines.Skip(1))
        {
            if (Field(Source) == GachaText.SourceTag(GachaRecordSource.Simulated))
            {
                continue;
            }

            var (row, error) = ParseRow(line, Field, catalog);
            if (row is null)
            {
                problems.Add(new GachaSheetProblem(line, error));
            }
            else
            {
                rows.Add(row);
            }

            string Field(string column) =>
                columns.TryGetValue(column, out var index) && index < fields.Count ? fields[index].Trim() : "";
        }

        return new GachaSheetReadResult(rows, problems);

        static GachaSheetReadResult Fail(int line, string error) => new([], [new GachaSheetProblem(line, error)]);
    }

    // 旧版 xls 和加密的 xlsx
    internal static bool IsOldFormat(byte[] bytes) => bytes is [0xD0, 0xCF, 0x11, 0xE0, ..];

    internal static bool HasHeader(IReadOnlyList<(int Line, IReadOnlyList<string> Fields)> rows) =>
        ContentRows(rows).Select(r => r.Fields).FirstOrDefault() is { } first && IsHeader(first);

    // 必填的列名允许少一个，由读取时说明缺的是哪个
    internal static bool IsHeader(IReadOnlyList<string> fields)
    {
        var columns = ColumnsOf(fields);
        return Required.Count(columns.ContainsKey) >= Required.Length - 1;
    }

    // 去掉空行和说明行
    private static IEnumerable<(int Line, IReadOnlyList<string> Fields)> ContentRows(
        IReadOnlyList<(int Line, IReadOnlyList<string> Fields)> rows) =>
        rows.Where(r => r.Fields.Any(f => !string.IsNullOrWhiteSpace(f)) && !r.Fields[0].TrimStart().StartsWith(NotePrefix));

    // 列名 → 第几列
    internal static Dictionary<string, int> ColumnsOf(IReadOnlyList<string> header)
    {
        var columns = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < header.Count; i++)
        {
            columns.TryAdd(header[i].Trim(), i);
        }

        return columns;
    }

    private static (GachaSheetRow? Row, string Error) ParseRow(int line, Func<string, string> field, GachaCatalog catalog)
    {
        if (ParseTime(field(Time)) is not { } time)
        {
            return (null, $"时间“{field(Time)}”无法识别，应为 2026-11-12 11:16:30，或者只写日期 2026-11-12");
        }

        if (FindPool(catalog, field(Pool)) is not { } pool)
        {
            return (null, $"没有名为“{field(Pool)}”的卡池，可以填的名称见模板里的“卡池名称”工作表");
        }

        if (field(Name) is not { Length: > 0 } name)
        {
            return (null, "没有填写名称");
        }

        if (ParseNumber(field(Rank), '星') is not (>= 3 and <= 5 and var rank))
        {
            return (null, $"星级“{field(Rank)}”应为 3、4 或 5");
        }

        int? pity = null;
        if (field(Pity).Length > 0)
        {
            pity = ParseNumber(field(Pity), '抽');
            if (pity is null or < 1)
            {
                return (null, $"第几抽“{field(Pity)}”应为正整数");
            }
        }

        return (new GachaSheetRow(
            line, time.Time, time.Precision, pool, name, field(Type), rank, pity, field(Source) == Official), "");
    }

    // 允许全角数字和多写的单位，比如“63抽”
    private static int? ParseNumber(string text, char unit) =>
        int.TryParse(text.Normalize(NormalizationForm.FormKC).TrimEnd(unit).Trim(), NumberStyles.None, Invariant, out var value)
            ? value
            : null;

    internal static (DateTimeOffset Time, GachaTimePrecision Precision)? ParseTime(string text)
    {
        text = text.Normalize(NormalizationForm.FormKC);
        foreach (var (precision, formats) in TimeFormats)
        {
            if (DateTime.TryParseExact(text, formats, Invariant, DateTimeStyles.None, out var time))
            {
                return (new DateTimeOffset(time, GachaRecordIds.ServerOffset), precision);
            }
        }

        return ParseSerial(text);
    }

    // 表格软件把日期存成从 1899-12-30 起的天数，小数部分是时间
    private static (DateTimeOffset Time, GachaTimePrecision Precision)? ParseSerial(string text)
    {
        if (!double.TryParse(text, NumberStyles.AllowDecimalPoint, Invariant, out var days) || days is < 40000 or > 80000)
        {
            return null;
        }

        var time = new DateTime(1899, 12, 30).AddSeconds(Math.Round(days * 86400));
        return (new DateTimeOffset(time, GachaRecordIds.ServerOffset),
            time.TimeOfDay == TimeSpan.Zero ? GachaTimePrecision.Day : GachaTimePrecision.Second);
    }

    // 导出时名单里没有的卡池写成“卡池 14”
    private static GachaPool? FindPool(GachaCatalog catalog, string name)
    {
        if (catalog.Pools.FirstOrDefault(p => p.Name == name || p.DisplayName == name) is { } pool)
        {
            return pool;
        }

        return name.Split(' ') is ["卡池", var number]
            && int.TryParse(number, NumberStyles.None, Invariant, out var type)
            && type is >= 1 and <= 99
                ? catalog.Find(type)
                : null;
    }
}
