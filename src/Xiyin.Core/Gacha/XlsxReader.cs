using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Xiyin.Core.Gacha;

// 读取 xlsx 第一个工作表里的文字和数字，不处理公式和格式
public static class XlsxReader
{
    private const int MaxColumns = 100;
    private const long MaxPartSize = 64 * 1024 * 1024;

    // 读不了返回 null；Line 是表格软件里显示的行号
    public static IReadOnlyList<(int Line, IReadOnlyList<string> Fields)>? Read(byte[] bytes)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(bytes));
            if (FirstSheetPath(zip) is not { } path || Load(zip, path) is not { } sheet)
            {
                return null;
            }

            var shared = Load(zip, "xl/sharedStrings.xml")?.Elements().Select(TextOf).ToList() ?? [];
            var rows = new List<(int, IReadOnlyList<string>)>();
            var line = 0;
            foreach (var row in sheet.Descendants().Where(e => e.Name.LocalName == "row"))
            {
                line = (int?)row.Attribute("r") ?? line + 1;
                rows.Add((line, ReadRow(row, shared)));
            }

            return rows;
        }
        catch (Exception e) when (e is InvalidDataException or XmlException or FormatException or OverflowException)
        {
            return null;
        }
    }

    private static List<string> ReadRow(XElement row, List<string> shared)
    {
        var fields = new List<string>();
        foreach (var cell in row.Elements().Where(e => e.Name.LocalName == "c"))
        {
            var column = (string?)cell.Attribute("r") is { } reference ? ColumnOf(reference) : fields.Count;
            if (column >= MaxColumns)
            {
                break;
            }

            // 空单元格不写在文件里
            while (fields.Count <= column)
            {
                fields.Add("");
            }

            fields[column] = ValueOf(cell, shared);
        }

        return fields;
    }

    private static string ValueOf(XElement cell, List<string> shared)
    {
        var type = (string?)cell.Attribute("t");
        if (type == "inlineStr")
        {
            return cell.Elements().FirstOrDefault(e => e.Name.LocalName == "is") is { } inline ? TextOf(inline) : "";
        }

        var value = cell.Elements().FirstOrDefault(e => e.Name.LocalName == "v")?.Value ?? "";
        if (type != "s")
        {
            return value;
        }

        var index = int.Parse(value, CultureInfo.InvariantCulture);
        return index >= 0 && index < shared.Count ? shared[index] : "";
    }

    // 一个单元格里不同颜色的文字分成几段；rPh 是注音，不算内容
    private static string TextOf(XElement element) =>
        string.Concat(element.Descendants()
            .Where(e => e.Name.LocalName == "t" && e.Parent?.Name.LocalName != "rPh")
            .Select(e => e.Value));

    // “C12”是第 3 列，从 0 数是 2
    private static int ColumnOf(string reference)
    {
        var column = 0;
        foreach (var c in reference.TakeWhile(char.IsAsciiLetterUpper))
        {
            column = Math.Min(column * 26 + (c - 'A' + 1), MaxColumns + 1);
        }

        return Math.Max(column - 1, 0);
    }

    private static string? FirstSheetPath(ZipArchive zip)
    {
        var id = Load(zip, "xl/workbook.xml")?.Descendants()
            .FirstOrDefault(e => e.Name.LocalName == "sheet")?.Attributes()
            .FirstOrDefault(a => a.Name.LocalName == "id" && a.Name.Namespace != XNamespace.None)?.Value;
        var target = (string?)Load(zip, "xl/_rels/workbook.xml.rels")?.Elements()
            .FirstOrDefault(e => (string?)e.Attribute("Id") == id)?.Attribute("Target");
        return target is null ? null
            : target.StartsWith('/') ? target[1..]
            : "xl/" + target;
    }

    private static XElement? Load(ZipArchive zip, string path)
    {
        if (zip.GetEntry(path) is not { } entry)
        {
            return null;
        }

        if (entry.Length > MaxPartSize)
        {
            throw new InvalidDataException($"{path} 太大");
        }

        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream);
        return XDocument.Load(reader).Root;
    }
}
