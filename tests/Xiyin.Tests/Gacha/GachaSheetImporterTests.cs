using System.IO.Compression;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Xiyin.Core.Gacha;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Gacha;

public sealed class GachaSheetImporterTests : IDisposable
{
    private const string Player = "100000001";
    private const string Header = "时间,卡池,名称,类型,星级,第几抽\n";

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly SqliteGachaRecordStore _store;
    private readonly GachaCatalogProvider _catalog;
    private readonly GachaTransfer _transfer;
    private readonly GachaSheetImporter _importer;
    private readonly string _path;

    public GachaSheetImporterTests()
    {
        Directory.CreateDirectory(_root);
        _path = Path.Combine(_root, "in.xlsx");
        _store = new SqliteGachaRecordStore(new XiyinDatabase(Path.Combine(_root, "data.db")));
        _catalog = new GachaCatalogProvider(Path.Combine(_root, "pools.json"));
        _transfer = new GachaTransfer(_store, new InMemorySettingStore(), _catalog, TimeProvider.System, "0.8.0");
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        _importer = new GachaSheetImporter(_store, _catalog, time, new Random(1));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void 列出全部记录_都已存在_没有新的()
    {
        Seed();

        var plan = Prepare(AllRecords());

        Assert.Equal(GachaCompletionKind.NothingNew, plan.Kind);
        Assert.Equal(23, plan.Skipped);
    }

    [Fact]
    public void 时间没有秒_没有新的()
    {
        Seed();

        var plan = Prepare(Regex.Replace(AllRecords(), @"(\d{4})-(\d\d)-(\d\d) (\d\d:\d\d):\d\d", "$1/$2/$3 $4"));

        Assert.Equal(GachaCompletionKind.NothingNew, plan.Kind);
        Assert.Equal(23, plan.Skipped);
    }

    [Fact]
    public void 只填五星和第几抽_自动补齐前面的()
    {
        Seed();

        var plan = Prepare(Header + "2024-06-01,角色活动唤取,安可,,5,63\n");
        _importer.Apply(plan);

        Assert.Equal(1, plan.Manual);
        Assert.Equal(62, plan.Simulated);
        Assert.Empty(plan.Warnings);
        var change = Assert.Single(plan.Changes);
        Assert.Null(change.PullsBefore);
        Assert.Equal((63, 62), (change.Pulls, change.Filled));
        Assert.Equal(new[] { 63, 12, 11 }, Pulls());
        Assert.All(plan.Records, r => Assert.True(GachaRecordIds.Matches(r)));
        Assert.All(plan.Records, r => Assert.Equal(new DateTime(2024, 6, 1), r.Time.Date));
    }

    [Fact]
    public void 改最早一个五星的第几抽_前面补齐_其他五星不变()
    {
        Seed();

        var plan = Prepare(AllRecords().Replace("忌炎,角色,5,12", "忌炎,角色,5,63"));
        _importer.Apply(plan);

        Assert.Equal(0, plan.Manual);
        Assert.Equal(51, plan.Simulated);
        var change = Assert.Single(plan.Changes);
        Assert.Equal(12, change.PullsBefore);
        Assert.Equal((63, 51), (change.Pulls, change.Filled));
        Assert.Equal(new[] { 63, 11 }, Pulls());
    }

    [Fact]
    public void 模板不改直接导入_没有新的()
    {
        Seed();

        var plan = Prepare(Template());

        Assert.Equal(GachaCompletionKind.NothingNew, plan.Kind);
        Assert.Equal(1, plan.Skipped);
    }

    [Fact]
    public void 模板里改第一个五星的抽数_再加更早的五星()
    {
        Seed();
        var text = Template().Replace("忌炎,角色,5,12", "忌炎,角色,5,63") + "2024-06-01,角色活动唤取,安可,,5,70\n";

        var plan = Prepare(text);
        _importer.Apply(plan);

        Assert.Equal(1, plan.Manual);
        Assert.Equal(69 + 51, plan.Simulated);
        Assert.Equal(new[] { 70, 63, 11 }, Pulls());
    }

    [Fact]
    public void 没有记录时也能保存模板()
    {
        var plan = Prepare(Template());

        Assert.Equal(GachaCompletionKind.NothingNew, plan.Kind);
        Assert.Equal(0, plan.Skipped);
    }

    [Fact]
    public void 在两个五星中间插入一个_后一个的抽数不变()
    {
        Seed();
        const string next = "2026-11-13 10:01:00,";

        var plan = Prepare(AllRecords().Replace(next, "2026-11-13 10:00:30,角色活动唤取,长离,角色,5,40,\n" + next));
        _importer.Apply(plan);

        Assert.Equal(1, plan.Manual);
        Assert.Equal(39, plan.Simulated);
        Assert.Contains(plan.Warnings, w => w.Text.Contains("“长离”在本机记录里没有出现过"));
        Assert.Contains(plan.Warnings, w => w.Text.Contains("比已有的官方记录晚"));
        Assert.Equal(new[] { 12, 40, 11 }, Pulls());
    }

    [Fact]
    public void 同一天只写日期_按表格里的顺序_再导入一次没有新的()
    {
        Seed();
        const string text = Header
            + "2024-06-01,角色活动唤取,长离,,5,40\n"
            + "2024-06-01,角色活动唤取,忌炎,,5,20\n"
            + "2024-06-01,角色活动唤取,安可,,5,1\n";

        _importer.Apply(Prepare(text));

        Assert.Equal(new[] { 40, 20, 1, 12, 11 }, Pulls());
        Assert.Equal(GachaCompletionKind.NothingNew, Prepare(text).Kind);
        Assert.Equal(GachaCompletionKind.NothingNew, Prepare(AllRecords()).Kind);
    }

    [Fact]
    public void 同一天的不挨着写_也按先后排()
    {
        Seed();

        _importer.Apply(Prepare(Header
            + "2024-06-02,角色活动唤取,长离,,5,40\n"
            + "2024-06-01,角色活动唤取,安可,,5,30\n"
            + "2024-06-02,角色活动唤取,忌炎,,5,20\n"));

        Assert.Equal(new[] { 30, 40, 20, 12, 11 }, Pulls());
    }

    [Theory]
    [InlineData("2024年6月1日", "５", "６３")]
    [InlineData("2024.6.1", "5星", "63抽")]
    [InlineData("2024/6/1", " 5 ", " 63 ")]
    public void 常见的其他写法也能读(string time, string rank, string pity)
    {
        Seed();

        var plan = Prepare(Header + $"{time},角色活动唤取,安可,,{rank},{pity}\n");

        Assert.Equal(GachaCompletionKind.Ready, plan.Kind);
        Assert.Equal(62, plan.Simulated);
    }

    [Fact]
    public void 几行都不对_一次全部列出来()
    {
        Seed();

        var plan = Prepare(Header
            + "昨天,角色活动唤取,安可,,5,63\n"
            + "2024-06-01,限定池,安可,,5,63\n"
            + "2024-06-01,角色活动唤取,安可,,5,\n");

        Assert.Equal(GachaCompletionKind.Invalid, plan.Kind);
        Assert.Equal(new[] { 2, 3, 4 }, plan.Problems.Select(p => p.Line));
    }

    [Fact]
    public void 第一个五星的抽数改小了_提示()
    {
        Seed();

        var plan = Prepare(Template().Replace("忌炎,角色,5,12", "忌炎,角色,5,8"));

        Assert.Contains("不能小于 12", Assert.Single(plan.Problems).Text);
    }

    [Fact]
    public void 官方记录的时间被改了_或者是别的账号的表格_提示()
    {
        Seed();

        var plan = Prepare(Template().Replace("2026-11-12 11:18:00", "2025-11-12 11:18:00"));

        Assert.Contains("本机没有这条“官方”记录", Assert.Single(plan.Problems).Text);
    }

    [Fact]
    public void 官方记录一条都对不上_只提示一次()
    {
        Seed();
        var text = AllRecords();
        _transfer.DeletePlayer(Player);

        var problem = Assert.Single(Prepare(text).Problems);

        Assert.Equal(0, problem.Line);
        Assert.Contains("请确认表格属于当前账号", problem.Text);
    }

    [Fact]
    public void 新增的五星比中间已有的记录还少_提示()
    {
        Seed();
        const string next = "2026-11-13 10:01:00,";

        var plan = Prepare(AllRecords().Replace(next, "2026-11-13 10:00:30,角色活动唤取,长离,角色,5,8,\n" + next));

        Assert.Contains("至少是 11", Assert.Single(plan.Problems).Text);
    }

    [Fact]
    public void 重复填写_可以导入但要核对()
    {
        Seed();
        const string row = "2024-06-01,角色活动唤取,忌炎,,5,40\n";

        var plan = Prepare(Header + row + row);

        Assert.Equal(GachaCompletionKind.Ready, plan.Kind);
        var warning = Assert.Single(plan.Warnings);
        Assert.Equal(3, warning.Line);
        Assert.Contains("和第 2 行相同", warning.Text);
    }

    // 表格软件保存后，文字放在共用的列表里，日期变成天数，空单元格不写
    [Fact]
    public void 表格软件保存过的_能读()
    {
        Seed();
        WriteWorkbook(
            "<sst><si><t>时间</t></si><si><t>卡池</t></si><si><t>名称</t></si><si><t>星级</t></si><si><t>第几抽</t></si>"
            + "<si><t>角色活动唤取</t></si><si><r><t>安</t></r><r><t>可</t></r></si></sst>",
            "<worksheet><sheetData>"
            + "<row r='3'><c r='A3' t='s'><v>0</v></c><c r='B3' t='s'><v>1</v></c><c r='C3' t='s'><v>2</v></c><c r='E3' t='s'><v>3</v></c><c r='F3' t='s'><v>4</v></c></row>"
            + "<row r='7'><c r='A7'><v>45444</v></c><c r='B7' t='s'><v>5</v></c><c r='C7' t='s'><v>6</v></c><c r='E7'><v>5</v></c><c r='F7'><v>63</v></c></row>"
            + "</sheetData></worksheet>");

        var plan = _importer.Prepare(Player, _path);

        Assert.Equal(GachaCompletionKind.Ready, plan.Kind);
        Assert.Equal(62, plan.Simulated);
        Assert.Equal(new DateTime(2024, 6, 1), Assert.Single(plan.Changes).Record.Time.Date);
    }

    [Fact]
    public void 行号和表格软件里一致()
    {
        Seed();
        WriteWorkbook(
            "<sst><si><t>时间</t></si><si><t>卡池</t></si><si><t>名称</t></si><si><t>星级</t></si></sst>",
            "<worksheet><sheetData>"
            + "<row r='8'><c r='A8' t='s'><v>0</v></c><c r='B8' t='s'><v>1</v></c><c r='C8' t='s'><v>2</v></c><c r='D8' t='s'><v>3</v></c></row>"
            + "<row r='15'><c r='A15' t='inlineStr'><is><t>昨天</t></is></c></row>"
            + "</sheetData></worksheet>");

        Assert.Equal(15, Assert.Single(_importer.Prepare(Player, _path).Problems).Line);
    }

    [Theory]
    [InlineData(new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x14, 0x00 }, "已损坏")]
    [InlineData(new byte[] { 0x61, 0x2C, 0x62 }, "不是 xlsx 表格")]
    [InlineData(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1 }, "另存为不加密的 xlsx")]
    public void 读不了的表格_写明原因(byte[] bytes, string error)
    {
        File.WriteAllBytes(_path, bytes);

        Assert.Contains(error, Assert.Single(_importer.Prepare(Player, _path).Problems).Text);
    }

    [Fact]
    public void 表格软件还开着文件_也能读()
    {
        Seed();
        WriteText(Header + "2024-06-01,角色活动唤取,安可,,5,63\n");
        using var opened = new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);

        Assert.Equal(GachaCompletionKind.Ready, _importer.Prepare(Player, _path).Kind);
    }

    [Theory]
    [InlineData("昨天,角色活动唤取,安可,,5,63", "时间“昨天”")]
    [InlineData("2027-06-01,角色活动唤取,忌炎,,5,63", "晚于现在")]
    [InlineData("2023-06-01,角色活动唤取,忌炎,,5,63", "早于国服开服")]
    [InlineData("2024-06-02,角色活动唤取,忌炎,,5,", "没有填写“第几抽”")]
    [InlineData("2024-06-01,没有的卡池,安可,,5,63", "没有的卡池")]
    [InlineData("2024-06-01,角色活动唤取,,,5,63", "没有填写名称")]
    [InlineData("2024-06-01,角色活动唤取,安可,,6,63", "星级")]
    [InlineData("2024-06-01,角色活动唤取,安可,,4,63", "安可")]
    [InlineData("2024-06-01,角色活动唤取,安可,,5,很多", "第几抽")]
    [InlineData("2024-06-01,角色活动唤取,忌炎,,5,81", "80 抽保底")]
    [InlineData("2024-06-01,武器活动唤取,安可,,5,63", "只能是武器")]
    [InlineData("2024-06-01,角色活动唤取,新的三星,,3,", "类型")]
    [InlineData("2024-06-02,角色活动唤取,维里奈,,5,63", "连续两次歪了")]
    public void 内容不对_整份不导入_写明行号(string row, string error)
    {
        Seed();

        var plan = Prepare(Header + "2024-06-01,角色活动唤取,安可,,5,63\n" + row + "\n");

        Assert.Equal(GachaCompletionKind.Invalid, plan.Kind);
        var problem = Assert.Single(plan.Problems);
        Assert.Equal(3, problem.Line);
        Assert.Contains(error, problem.Text);
        Assert.Empty(plan.Records);
    }

    [Fact]
    public void 缺少必填的列()
    {
        var plan = Prepare("时间,卡池,名称\n2024-06-01,角色活动唤取,安可\n");

        Assert.Equal(GachaCompletionKind.Invalid, plan.Kind);
        Assert.Contains("星级", Assert.Single(plan.Problems).Text);
    }

    [Fact]
    public void 本机没有官方记录_不能补齐()
    {
        var plan = Prepare(Header + "2024-06-01,角色活动唤取,安可,,5,63\n");

        Assert.Equal(GachaCompletionKind.NeedOfficialRecords, plan.Kind);
    }

    [Fact]
    public void 删除补全的记录_和补全前一样()
    {
        Seed();
        var before = _store.GetAll(Player);
        _importer.Apply(Prepare(Header + "2024-06-01,角色活动唤取,安可,,5,63\n"));

        Assert.Equal(63, _transfer.DeleteCompleted(Player));
        Assert.Equal(before, _store.GetAll(Player));
    }

    [Fact]
    public void 导出JSON再导入_保留来源()
    {
        Seed();
        _importer.Apply(Prepare(Header + "2024-06-01,角色活动唤取,安可,,5,63\n"));
        var json = Path.Combine(_root, "out.json");
        _transfer.Export(Player, json);

        var other = new SqliteGachaRecordStore(new XiyinDatabase(Path.Combine(_root, "other.db")));
        var outcome = new GachaTransfer(other, new InMemorySettingStore(), _catalog, TimeProvider.System, "0.8.0").Import(json);

        Assert.Equal(86, outcome.Added);
        Assert.Equal(_store.GetAll(Player), other.GetAll(Player));
    }

    [Fact]
    public void 文件不存在()
    {
        Assert.Equal(GachaCompletionKind.Unreadable, _importer.Prepare(Player, _path).Kind);
    }

    private GachaCompletionPlan Prepare(string text)
    {
        WriteText(text);
        return _importer.Prepare(Player, _path);
    }

    // 测试里用逗号分隔的文字表示表格，每行一条
    private void WriteText(string text)
    {
        var rows = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select((line, i) =>
            $"<row r='{i + 1}'>{string.Concat(line.Split(',').Select(f => $"<c t='inlineStr'><is><t>{f}</t></is></c>"))}</row>");
        WriteWorkbook("<sst/>", $"<worksheet><sheetData>{string.Concat(rows)}</sheetData></worksheet>");
    }

    private string AllRecords()
    {
        var path = Path.Combine(_root, "out.xlsx");
        _transfer.Export(Player, path);

        // 去掉只有数据表格才有的列
        return string.Concat(ReadText(path).Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => string.Join(',', line.Split(',').Take(7)) + "\n"));
    }

    private string Template()
    {
        var path = Path.Combine(_root, "template.xlsx");
        _transfer.ExportTemplate(Player, path);
        return ReadText(path);
    }

    private static string ReadText(string path) =>
        string.Concat(XlsxReader.Read(File.ReadAllBytes(path))!.Select(r => string.Join(',', r.Fields) + "\n"));

    private void WriteWorkbook(string sharedStrings, string sheet)
    {
        using var zip = new ZipArchive(File.Create(_path), ZipArchiveMode.Create);
        Add("xl/workbook.xml", "<workbook xmlns:r='urn:r'><sheets><sheet name='表' r:id='rId1'/></sheets></workbook>");
        Add("xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id='rId1' Target='worksheets/sheet1.xml'/></Relationships>");
        Add("xl/sharedStrings.xml", sharedStrings);
        Add("xl/worksheets/sheet1.xml", sheet);

        void Add(string path, string xml)
        {
            using var writer = new StreamWriter(zip.CreateEntry(path).Open());
            writer.Write(xml);
        }
    }

    private IEnumerable<int> Pulls() =>
        Assert.Single(GachaStats.ComputeAll(_catalog.Catalog, _store.GetAll(Player))).FiveStars.Select(f => f.Pulls);

    // 角色活动唤取 23 条：第 12 抽忌炎，再 11 抽今汐
    private void Seed() =>
        _store.Merge(GachaRecordIds.Assign(Player, 1,
        [
            GachaSamples.Item("2026-11-13 10:01:00", "今汐", "1304", "角色", 5),
            .. GachaSamples.TenPull("2026-11-13 10:00:00"),
            GachaSamples.Item("2026-11-12 11:18:00", "忌炎", "1404", "角色", 5),
            GachaSamples.Item("2026-11-12 11:17:00", "散华", "1102", "角色", 4),
            .. GachaSamples.TenPull("2026-11-12 11:16:30"),
        ]));
}
