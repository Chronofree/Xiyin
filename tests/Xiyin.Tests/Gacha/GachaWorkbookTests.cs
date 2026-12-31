using System.IO.Compression;
using System.Xml.Linq;
using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaWorkbookTests
{
    private static readonly GachaCatalog Catalog = GachaCatalogProvider.LoadBuiltIn();
    private static readonly DateTimeOffset Start = new(2026, 11, 12, 11, 16, 30, GachaRecordIds.ServerOffset);

    [Fact]
    public void 导出_从旧到新_第几抽按卡池分别算_五星后重新数()
    {
        var rows = Export(
            Record(1, 0, "三星武器", "武器", 3),
            Record(3, 1, "四星角色", "角色", 4),
            Record(1, 2, "安可", "角色", 5),
            Record(1, 3, "三星武器", "武器", 3));

        Assert.Equal(
            new[]
            {
                "时间,卡池,名称,类型,星级,第几抽,来源",
                "2026-11-12 11:16:30,角色活动唤取,三星武器,武器,3,1,官方",
                "2026-11-12 11:16:31,角色常驻唤取,四星角色,角色,4,1,官方",
                "2026-11-12 11:16:32,角色活动唤取,安可,角色,5,2,官方",
                "2026-11-12 11:16:33,角色活动唤取,三星武器,武器,3,1,官方",
            },
            rows);
    }

    [Fact]
    public void 导出_时间用国服时间()
    {
        var record = Record(1, 0, "安可", "角色", 5) with { Time = Start.ToUniversalTime() };

        Assert.StartsWith("2026-11-12 11:16:30,", Export(record)[1]);
    }

    [Fact]
    public void 导出_补全的记录写明来源()
    {
        var record = Record(1, 0, "安可", "角色", 5);

        Assert.EndsWith(",手动", Export(record with { Source = GachaRecordSource.Manual })[1]);
        Assert.EndsWith(",模拟", Export(record with { Source = GachaRecordSource.Simulated })[1]);
    }

    [Theory]
    [InlineData("甲<乙>&\"丙\"")]
    [InlineData("源能臂铠·测肆")]
    [InlineData(" 前后空格 ")]
    public void 导出_特殊字符读回来不变(string name)
    {
        var rows = XlsxReader.Read(GachaWorkbook.WriteRecords([Record(1, 0, name, "武器", 3)], Catalog))!;

        Assert.Equal(name, rows[1].Fields[2]);
    }

    [Fact]
    public void 模板_列出每个卡池最早的五星()
    {
        var rows = XlsxReader.Read(GachaWorkbook.WriteTemplate(
        [
            Record(3, 0, "三星武器", "武器", 3),
            Record(3, 1, "维里奈", "角色", 5),
            Record(1, 2, "忌炎", "角色", 5),
            Record(1, 3, "安可", "角色", 5),
        ], Catalog))!;

        Assert.Equal(new[] { "2026-11-12 11:16:32", "角色活动唤取", "忌炎", "角色", "5", "1", "官方" }, rows[^2].Fields);
        Assert.Equal(new[] { "2026-11-12 11:16:31", "角色常驻唤取", "维里奈", "角色", "5", "2", "官方" }, rows[^1].Fields);
        Assert.Equal(rows.Count, rows[^1].Line);
        Assert.Single(rows, r => r.Fields[0] == "时间");
        Assert.All(rows.SkipLast(2).Where(r => r.Fields[0] != "时间"), r => Assert.StartsWith("#", r.Fields[0]));
    }

    [Fact]
    public void 模板_第二个工作表列出全部卡池名称_下拉列表用它()
    {
        using var zip = new ZipArchive(new MemoryStream(GachaWorkbook.WriteTemplate([], Catalog)));

        Assert.Equal(Catalog.Pools.Select(p => p.Name), Load(zip, "xl/worksheets/sheet2.xml").Descendants().Where(e => e.Name.LocalName == "t").Select(e => e.Value));
        Assert.Contains($"$A$1:$A${Catalog.Pools.Count}", Load(zip, "xl/worksheets/sheet1.xml").ToString());
    }

    [Fact]
    public void 每个部分都是正确的XML()
    {
        GachaRecord[] records = [Record(1, 0, "<忌炎>&", "角色", 5)];
        foreach (var bytes in new[] { GachaWorkbook.WriteRecords(records, Catalog), GachaWorkbook.WriteTemplate(records, Catalog) })
        {
            using var zip = new ZipArchive(new MemoryStream(bytes));
            Assert.All(zip.Entries, e => Assert.NotNull(Load(zip, e.FullName).Root));
        }
    }

    // 只看和模板相同的前 7 列
    private static List<string> Export(params GachaRecord[] records) =>
        XlsxReader.Read(GachaWorkbook.WriteRecords(records, Catalog))!.Select(r => string.Join(',', r.Fields.Take(7))).ToList();

    private static XDocument Load(ZipArchive zip, string path)
    {
        using var stream = zip.GetEntry(path)!.Open();
        return XDocument.Load(stream);
    }

    private static GachaRecord Record(int pool, int second, string name, string type, int rank) =>
        new("100000001", $"id{second:D4}", pool, Start.AddSeconds(second), "1", name, type, rank, 1);
}
