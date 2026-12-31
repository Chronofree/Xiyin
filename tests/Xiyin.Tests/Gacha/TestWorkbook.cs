using System.IO.Compression;
using System.Security;

namespace Xiyin.Tests.Gacha;

// 用任意内容写一个最简单的 xlsx
internal static class TestWorkbook
{
    public static byte[] Write(IEnumerable<IReadOnlyList<string>> rows)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "xl/workbook.xml", "<workbook xmlns:r='urn:r'><sheets><sheet name='表' r:id='rId1'/></sheets></workbook>");
            Add(zip, "xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id='rId1' Target='worksheets/sheet1.xml'/></Relationships>");
            Add(zip, "xl/worksheets/sheet1.xml", $"<worksheet><sheetData>{string.Concat(rows.Select(RowXml))}</sheetData></worksheet>");
        }

        return stream.ToArray();
    }

    private static string RowXml(IReadOnlyList<string> fields) =>
        $"<row>{string.Concat(fields.Select(f => $"<c t='inlineStr'><is><t>{SecurityElement.Escape(f)}</t></is></c>"))}</row>";

    private static void Add(ZipArchive zip, string path, string xml)
    {
        using var writer = new StreamWriter(zip.CreateEntry(path).Open());
        writer.Write(xml);
    }
}
