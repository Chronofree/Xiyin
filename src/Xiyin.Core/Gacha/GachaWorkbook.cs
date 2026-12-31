using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace Xiyin.Core.Gacha;

// 写 xlsx：导出的数据表格（读取在 GachaDataSheet），以及补全用的模板（读取在 GachaSheetReader）
public static class GachaWorkbook
{
    private const string PoolSheet = "卡池名称";
    private const int LastInputRow = 1000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // 和 Styles 里 cellXfs 的顺序相同
    private enum Style
    {
        Default,

        Note,

        Important,

        Header,

        Text,

        Example,

        Editable,

        Locked,
    }

    private static readonly (string Text, Style Style)[] Notes =
    [
        ("“#”开头的是说明和示例，不会导入，可以保留。", Style.Note),
        ("重要：“官方”的行是每个卡池最早的五星，只改黄色的“第几抽”，其他列不要改。改成实际抽数后，它前面的记录会自动补齐。", Style.Important),
        ("重要：更早的五星加在最下面，每个一行，“第几抽”必填，不确定时填大概的抽数。三星和四星不用填。", Style.Important),
        ("重要：列名不要改，也不要删除列。", Style.Important),
        ("时间可以只写日期，比如 2024-06-01；同一天抽到几个时，先抽到的写在上面。显示成 #### 时，把这一列拉宽即可。", Style.Note),
        ("卡池从单元格右边的下拉列表里选，全部名称在下方的“卡池名称”工作表里。类型和来源可以留空。", Style.Note),
        ("“第几抽”是从上一个五星之后数起的抽数。填完直接保存，再在汐音里选择这个文件。", Style.Note),
    ];

    private static readonly string[] Header =
    [
        GachaSheetReader.Time, GachaSheetReader.Pool, GachaSheetReader.Name, GachaSheetReader.Type,
        GachaSheetReader.Rank, GachaSheetReader.Pity, GachaSheetReader.Source,
    ];

    // 全部记录，从旧到新；后四列用来完整还原
    public static byte[] WriteRecords(IReadOnlyList<GachaRecord> records, GachaCatalog catalog)
    {
        var rows = new StringBuilder();
        var number = 1;
        AppendRow(rows, number++, 21, Header
            .Concat([GachaSheetReader.Player, GachaSheetReader.ItemId, GachaSheetReader.Count, GachaSheetReader.RecordId])
            .Select(c => (c, Style.Header)));

        // 记录表是从新到旧
        foreach (var (record, pity) in GachaRecordTable.Build(records).Reverse())
        {
            // 星级、第几抽和数量是数字，方便统计；UID 和编号是文字，不会被改成科学计数法
            AppendRow(rows, number++, 18, Fields(record, pity, catalog)
                .Concat([record.PlayerId, record.ItemId, record.Count.ToString(Invariant), record.Id])
                .Select((value, column) => (value, column is 4 or 5 or 9 ? Style.Default : Style.Text)));
        }

        return Pack(("抽卡记录", RecordSheet.Replace("{Rows}", rows.ToString())));
    }

    // 补全用的模板：填写说明、示例，以及每个卡池最早的五星
    public static byte[] WriteTemplate(IReadOnlyList<GachaRecord> records, GachaCatalog catalog) =>
        Pack(("补全记录", InputSheet(records, catalog)), (PoolSheet, PoolNames(catalog)));

    private static byte[] Pack(params (string Name, string Xml)[] sheets)
    {
        var types = new StringBuilder();
        var names = new StringBuilder();
        var relations = new StringBuilder();
        for (var i = 1; i <= sheets.Length; i++)
        {
            types.Append(Invariant, $"<Override PartName=\"/xl/worksheets/sheet{i}.xml\" ContentType=\"{SheetContentType}\"/>");
            names.Append(Invariant, $"<sheet name=\"{sheets[i - 1].Name}\" sheetId=\"{i}\" r:id=\"rId{i}\"/>");
            relations.Append(Invariant, $"<Relationship Id=\"rId{i}\" Type=\"{SheetRelation}\" Target=\"worksheets/sheet{i}.xml\"/>");
        }

        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "[Content_Types].xml", ContentTypes.Replace("{Sheets}", types.ToString()));
            Add(zip, "_rels/.rels", PackageRelations);
            Add(zip, "xl/workbook.xml", Workbook.Replace("{Sheets}", names.ToString()));
            Add(zip, "xl/_rels/workbook.xml.rels", WorkbookRelations.Replace("{Sheets}", relations.ToString()));
            Add(zip, "xl/styles.xml", Styles);
            for (var i = 1; i <= sheets.Length; i++)
            {
                Add(zip, $"xl/worksheets/sheet{i}.xml", sheets[i - 1].Xml);
            }
        }

        return stream.ToArray();
    }

    private static string[] Fields(GachaRecord record, int pity, GachaCatalog catalog) =>
    [
        record.Time.ToOffset(GachaRecordIds.ServerOffset).ToString("yyyy-MM-dd HH:mm:ss", Invariant),
        catalog.Find(record.PoolType).Name,
        record.Name,
        record.ItemType,
        record.Rank.ToString(Invariant),
        pity.ToString(Invariant),
        record.Source == GachaRecordSource.Official ? GachaSheetReader.Official : GachaText.SourceTag(record.Source),
    ];

    private static string InputSheet(IReadOnlyList<GachaRecord> records, GachaCatalog catalog)
    {
        var rows = new StringBuilder();
        var merges = new StringBuilder();
        var number = 1;
        foreach (var (text, style) in Notes)
        {
            AppendRow(rows, number, 21, [($"{GachaSheetReader.NotePrefix} {text}", style)]);
            merges.Append(Invariant, $"<mergeCell ref=\"A{number}:G{number}\"/>");
            number++;
        }

        AppendRow(rows, number++, 21, Header.Select(c => (c, Style.Header)));
        AppendRow(rows, number++, 18, new[] { $"{GachaSheetReader.NotePrefix} 示例 2024-06-01", "角色活动唤取", "安可", "角色", "5", "63", "" }
            .Select(v => (v, Style.Example)));

        var firstInput = number;
        foreach (var (record, pity) in FirstFiveStars(records))
        {
            AppendRow(rows, number++, 18, Fields(record, pity, catalog)
                .Select((value, column) => (value, column == 5 ? Style.Editable : Style.Locked)));
        }

        return Sheet
            .Replace("{Rows}", rows.ToString())
            .Replace("{MergeCount}", Notes.Length.ToString(Invariant))
            .Replace("{Merges}", merges.ToString())
            .Replace("{First}", firstInput.ToString(Invariant))
            .Replace("{Last}", LastInputRow.ToString(Invariant))
            .Replace("{PoolSheet}", PoolSheet)
            .Replace("{PoolCount}", catalog.Pools.Count.ToString(Invariant));
    }

    // 每个卡池最早的五星和它现在的抽数
    private static IEnumerable<GachaRecordRow> FirstFiveStars(IReadOnlyList<GachaRecord> records) =>
        GachaRecordTable.Build(records)
            .Where(r => r.Record.Rank == 5)
            .GroupBy(r => r.Record.PoolType)
            .OrderBy(g => g.Key)
            .Select(g => g.Last());

    private static string PoolNames(GachaCatalog catalog)
    {
        var rows = new StringBuilder();
        for (var i = 0; i < catalog.Pools.Count; i++)
        {
            AppendRow(rows, i + 1, 18, [(catalog.Pools[i].Name, Style.Default)]);
        }

        return PoolNameSheet.Replace("{Rows}", rows.ToString());
    }

    // 只有数字的写成数字，其他和文本格式的写成文字
    private static void AppendRow(StringBuilder text, int number, int height, IEnumerable<(string Value, Style Style)> cells)
    {
        text.Append(Invariant, $"<row r=\"{number}\" ht=\"{height}\" customHeight=\"1\">");
        var column = 'A';
        foreach (var (value, style) in cells)
        {
            var start = string.Create(Invariant, $"<c r=\"{column++}{number}\" s=\"{(int)style}\"");
            text.Append(value.Length == 0 ? $"{start}/>"
                : style != Style.Text && value.All(char.IsAsciiDigit) ? $"{start}><v>{value}</v></c>"
                : $"{start} t=\"inlineStr\"><is><t xml:space=\"preserve\">{SecurityElement.Escape(value)}</t></is></c>");
        }

        text.Append("</row>");
    }

    private static void Add(ZipArchive zip, string path, string xml)
    {
        using var stream = zip.CreateEntry(path).Open();
        stream.Write(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + xml));
    }

    private const string SheetContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";
    private const string SheetRelation = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet";

    private const string ContentTypes = """
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
        <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
        <Default Extension="xml" ContentType="application/xml"/>
        <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
        <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
        {Sheets}
        </Types>
        """;

    private const string PackageRelations = """
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
        <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
        </Relationships>
        """;

    private const string Workbook = """
        <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
        <bookViews><workbookView/></bookViews>
        <sheets>{Sheets}</sheets>
        </workbook>
        """;

    private const string WorkbookRelations = """
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
        {Sheets}
        <Relationship Id="rIdStyles" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
        </Relationships>
        """;

    // numFmtId 49 是文本格式：日期照原样保存，不会变成 ####，也不会丢掉秒
    private const string Styles = """
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
        <fonts count="4">
        <font><sz val="11"/><name val="微软雅黑"/></font>
        <font><b/><sz val="11"/><color rgb="FFC00000"/><name val="微软雅黑"/></font>
        <font><sz val="11"/><color rgb="FF6B6B6B"/><name val="微软雅黑"/></font>
        <font><b/><sz val="11"/><name val="微软雅黑"/></font>
        </fonts>
        <fills count="4">
        <fill><patternFill patternType="none"/></fill>
        <fill><patternFill patternType="gray125"/></fill>
        <fill><patternFill patternType="solid"><fgColor rgb="FFDCE6F1"/></patternFill></fill>
        <fill><patternFill patternType="solid"><fgColor rgb="FFFFF2B3"/></patternFill></fill>
        </fills>
        <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
        <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
        <cellXfs count="8">
        <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
        <xf numFmtId="0" fontId="2" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment vertical="center"/></xf>
        <xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment vertical="center"/></xf>
        <xf numFmtId="0" fontId="3" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1" applyAlignment="1"><alignment vertical="center"/></xf>
        <xf numFmtId="49" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
        <xf numFmtId="49" fontId="2" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1"/>
        <xf numFmtId="0" fontId="3" fillId="3" borderId="0" xfId="0" applyFont="1" applyFill="1" applyAlignment="1"><alignment horizontal="left"/></xf>
        <xf numFmtId="49" fontId="2" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1"/>
        </cellXfs>
        <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
        </styleSheet>
        """;

    private const string Sheet = """
        <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
        <sheetFormatPr defaultRowHeight="18"/>
        <cols>
        <col min="1" max="1" width="25" style="4" customWidth="1"/>
        <col min="2" max="2" width="34" customWidth="1"/>
        <col min="3" max="3" width="20" customWidth="1"/>
        <col min="4" max="6" width="11" customWidth="1"/>
        <col min="7" max="7" width="25" customWidth="1"/>
        </cols>
        <sheetData>{Rows}</sheetData>
        <mergeCells count="{MergeCount}">{Merges}</mergeCells>
        <dataValidations count="4">
        <dataValidation type="list" allowBlank="1" showErrorMessage="1" errorTitle="卡池名称不对" error="请从下拉列表里选择卡池。" sqref="B{First}:B{Last}"><formula1>'{PoolSheet}'!$A$1:$A${PoolCount}</formula1></dataValidation>
        <dataValidation type="list" allowBlank="1" showErrorMessage="1" errorTitle="类型不对" error="请填写角色或武器，也可以留空。" sqref="D{First}:D{Last}"><formula1>"角色,武器"</formula1></dataValidation>
        <dataValidation type="whole" allowBlank="1" showErrorMessage="1" errorTitle="星级不对" error="星级应为 3、4 或 5。" sqref="E{First}:E{Last}"><formula1>3</formula1><formula2>5</formula2></dataValidation>
        <dataValidation type="whole" allowBlank="1" showErrorMessage="1" errorTitle="第几抽不对" error="应为 1 到 80 的整数。" sqref="F{First}:F{Last}"><formula1>1</formula1><formula2>80</formula2></dataValidation>
        </dataValidations>
        </worksheet>
        """;

    private const string RecordSheet = """
        <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
        <sheetViews><sheetView workbookViewId="0"><pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>
        <sheetFormatPr defaultRowHeight="18"/>
        <cols>
        <col min="1" max="1" width="25" style="4" customWidth="1"/>
        <col min="2" max="2" width="34" customWidth="1"/>
        <col min="3" max="3" width="24" customWidth="1"/>
        <col min="4" max="7" width="11" customWidth="1"/>
        <col min="8" max="9" width="14" style="4" customWidth="1"/>
        <col min="10" max="10" width="9" customWidth="1"/>
        <col min="11" max="11" width="22" style="4" customWidth="1"/>
        </cols>
        <sheetData>{Rows}</sheetData>
        <ignoredErrors><ignoredError sqref="H1:K100000" numberStoredAsText="1"/></ignoredErrors>
        </worksheet>
        """;

    private const string PoolNameSheet = """
        <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
        <cols><col min="1" max="1" width="36" customWidth="1"/></cols>
        <sheetData>{Rows}</sheetData>
        </worksheet>
        """;
}
