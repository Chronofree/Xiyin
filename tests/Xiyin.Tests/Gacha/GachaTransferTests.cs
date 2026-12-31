using System.Text;
using Microsoft.Data.Sqlite;
using Xiyin.Core.Gacha;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Gacha;

public sealed class GachaTransferTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly SqliteGachaRecordStore _store;
    private readonly InMemorySettingStore _settings = new();
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 11, 17, 12, 0, 0, TimeSpan.Zero))
    {
        Zone = TimeZoneInfo.CreateCustomTimeZone("UTC+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8"),
    };

    private readonly GachaTransfer _transfer;

    public GachaTransferTests()
    {
        Directory.CreateDirectory(_root);
        _store = new SqliteGachaRecordStore(new XiyinDatabase(Path.Combine(_root, "data.db")));
        _transfer = new GachaTransfer(_store, _settings, Catalog(), _time, "0.2.0");
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void 建议的文件名_完整UID加本地日期()
    {
        Assert.Equal("Xiyin-抽卡记录-100000001-20261117.json", _transfer.SuggestedFileName("100000001"));
    }

    [Fact]
    public void 导出再导入另一个数据库_记录相同()
    {
        _store.Merge(Records("100000001"));
        var path = Path.Combine(_root, "out.json");

        var exported = _transfer.Export("100000001", path);

        Assert.Equal(GachaExportKind.Exported, exported.Kind);
        Assert.Equal(11, exported.Count);
        Assert.False(File.Exists(path + ".xiyin-tmp"));

        var other = new SqliteGachaRecordStore(new XiyinDatabase(Path.Combine(_root, "other.db")));
        var imported = new GachaTransfer(other, new InMemorySettingStore(), Catalog(), _time, "0.2.0").Import(path);

        Assert.Equal(GachaImportKind.Imported, imported.Kind);
        Assert.Equal(11, imported.Added);
        Assert.Equal(_store.GetAll("100000001"), other.GetAll("100000001"));
    }

    [Fact]
    public void 导出_只导出指定账号()
    {
        _store.Merge(Records("100000001"));
        _store.Merge(Records("200000002"));
        var path = Path.Combine(_root, "out.json");

        _transfer.Export("100000001", path);

        var json = File.ReadAllText(path, Encoding.UTF8);
        Assert.Contains("100000001", json);
        Assert.DoesNotContain("200000002", json);
    }

    // 补全的记录也要完整还原
    [Theory]
    [InlineData("out.json")]
    [InlineData("out.XLSX")]
    public void 两种格式_导出再导入都完整还原(string fileName)
    {
        var time = new DateTimeOffset(2024, 6, 1, 0, 0, 1, GachaRecordIds.ServerOffset);
        _store.Merge(Records("100000001"));
        _store.Merge(
        [
            new GachaRecord("100000001", GachaRecordIds.ForCompleted(time, 1, 1), 1, time, GachaItems.NameOnly("长离", "角色", 5).ItemId, "长离", "角色", 5, 1, GachaRecordSource.Manual),
            new GachaRecord("100000001", GachaRecordIds.ForCompleted(time.AddSeconds(-1), 1, 1), 1, time.AddSeconds(-1), "901", "物品01", "武器", 3, 1, GachaRecordSource.Simulated),
        ]);
        var path = Path.Combine(_root, fileName);
        _transfer.Export("100000001", path);

        var other = new SqliteGachaRecordStore(new XiyinDatabase(Path.Combine(_root, "other.db")));
        var imported = new GachaTransfer(other, new InMemorySettingStore(), Catalog(), _time, "0.8.0").Import(path);

        Assert.Equal(GachaFileKind.Data, _transfer.Check(path).Kind);
        Assert.Equal(13, imported.Added);
        Assert.Equal(_store.GetAll("100000001"), other.GetAll("100000001"));
    }

    [Fact]
    public void 按内容识别_和文件名无关()
    {
        _store.Merge(Records("100000001"));
        var data = Path.Combine(_root, "补全模板.xlsx");
        var template = Path.Combine(_root, "抽卡记录.xlsx");
        var renamed = Path.Combine(_root, "改了扩展名.json");
        _transfer.Export("100000001", data);
        _transfer.ExportTemplate("100000001", template);
        File.Copy(data, renamed);

        Assert.Equal(GachaFileKind.Data, _transfer.Check(data).Kind);
        Assert.Equal(GachaFileKind.Completion, _transfer.Check(template).Kind);
        Assert.Equal(GachaFileKind.Data, _transfer.Check(renamed).Kind);
        Assert.Equal(GachaImportKind.Imported, _transfer.Import(renamed).Kind);
        Assert.Equal(GachaFileKind.Unreadable, _transfer.Check(Path.Combine(_root, "没有.json")).Kind);
    }

    [Fact]
    public void 导出_没有记录()
    {
        Assert.Equal(GachaExportKind.NoRecords, _transfer.Export("100000001", Path.Combine(_root, "out.json")).Kind);
    }

    [Fact]
    public void 导出_目录不存在_失败()
    {
        _store.Merge(Records("100000001"));

        var outcome = _transfer.Export("100000001", Path.Combine(_root, "没有这个目录", "out.json"));

        Assert.Equal(GachaExportKind.Failed, outcome.Kind);
        Assert.NotNull(outcome.Error);
    }

    [Fact]
    public void 导入_本机已有的不重复_只加新的()
    {
        var all = Records("100000001");
        var path = Path.Combine(_root, "in.json");
        File.WriteAllBytes(path, GachaExchange.Write(new GachaExchangePlayer("100000001", all), _time.Now, "0.2.0"));
        _store.Merge(all.Take(10).ToList());

        var outcome = _transfer.Import(path);

        Assert.Equal(11, outcome.InFile);
        Assert.Equal(1, outcome.Added);
    }

    [Fact]
    public void 导入_格式不对_一条都不存()
    {
        var path = Path.Combine(_root, "in.json");
        File.WriteAllText(path, """
            {"wuwa":[{"uid":"100000001","list":[
              {"id":"17944533900101","gacha_type":"1","time":"2026-11-12 11:16:30","item_id":"1512","name":"莉莉","item_type":"角色","rank_type":"5"},
              {"id":"坏的","gacha_type":"1","time":"2026-11-12 11:16:31","item_id":"1512","name":"莉莉","item_type":"角色","rank_type":"5"}
            ]}]}
            """);

        var outcome = _transfer.Import(path);

        Assert.Equal(GachaImportKind.Invalid, outcome.Kind);
        Assert.Equal(2, outcome.Parse?.RecordIndex);
        Assert.Empty(_store.GetPlayerIds());
    }

    [Fact]
    public void 导入_文件不存在()
    {
        Assert.Equal(GachaImportKind.Unreadable, _transfer.Import(Path.Combine(_root, "没有.json")).Kind);
    }

    [Fact]
    public void 删除账号_只删这个账号_保存的链接属于它时清掉()
    {
        _store.Merge(Records(GachaSamples.Link.PlayerId));
        _store.Merge(Records("200000002"));
        _settings.Set(SettingKeys.GachaLastLink, GachaSamples.Link.Url);
        _settings.Set(SettingKeys.GachaLastUpdate, $"{GachaSamples.Link.PlayerId}:1798000000,200000002:1798000001");

        var outcome = _transfer.DeletePlayer(GachaSamples.Link.PlayerId);

        Assert.Equal(11, outcome.Deleted);
        Assert.True(outcome.LinkCleared);
        Assert.Equal(new[] { "200000002" }, _store.GetPlayerIds());
        Assert.Equal("200000002:1798000001", _settings.Get(SettingKeys.GachaLastUpdate));
        Assert.Null(GachaLinkParser.Parse(_settings.Get(SettingKeys.GachaLastLink) ?? ""));
    }

    [Fact]
    public void 删除账号_保存的链接属于别的账号时保留()
    {
        _store.Merge(Records("200000002"));
        _settings.Set(SettingKeys.GachaLastLink, GachaSamples.Link.Url);

        var outcome = _transfer.DeletePlayer("200000002");

        Assert.False(outcome.LinkCleared);
        Assert.Equal(GachaSamples.Link.Url, _settings.Get(SettingKeys.GachaLastLink));
    }

    [Fact]
    public void 导入含补全记录的备份_本机有更多官方记录_不冲突()
    {
        var time = new DateTimeOffset(2026, 11, 12, 11, 16, 29, GachaRecordIds.ServerOffset);
        var completed = new GachaRecord(
            "100000001", GachaRecordIds.ForCompleted(time, 1, 1), 1, time, "3", "三星", "武器", 3, 1, GachaRecordSource.Simulated);
        var all = Records("100000001");
        var path = Path.Combine(_root, "in.json");
        File.WriteAllBytes(path, GachaExchange.Write(
            new GachaExchangePlayer("100000001", [completed, .. all.Take(5)]), _time.Now, "0.8.0"));
        _store.Merge(all);

        var first = _transfer.Import(path);
        var again = _transfer.Import(path);

        Assert.Equal(1, first.Added);
        Assert.Equal(0, again.Added);
        Assert.Equal(0, again.SkippedCompleted);
        Assert.Equal(12, _store.GetAll("100000001").Count);
    }

    // 没有自定义文件，用内置的卡池数据
    private GachaCatalogProvider Catalog() => new(Path.Combine(_root, "pools.json"));

    private static List<GachaRecord> Records(string playerId) =>
        GachaRecordIds.Assign(playerId, 1, GachaSamples.TenPull("2026-11-12 11:16:30"))
            .Concat(GachaRecordIds.Assign(playerId, 3, [GachaSamples.Item("2026-11-17 02:04:43")]))
            .ToList();
}