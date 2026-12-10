using Microsoft.Data.Sqlite;
using Xiyin.Core.Gacha;
using Xiyin.Core.Storage;

namespace Xiyin.Tests.Gacha;

public sealed class GachaRecordStoreTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly SqliteGachaRecordStore _store;

    public GachaRecordStoreTests()
    {
        Directory.CreateDirectory(_root);
        _store = new SqliteGachaRecordStore(new XiyinDatabase(Path.Combine(_root, "data.db")));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void 保存后能读回_字段不变()
    {
        var records = GachaRecordIds.Assign("p1", 1,
        [
            GachaSamples.Item("2026-11-12 11:16:30", "莉莉", "1512", "角色", 5),
            GachaSamples.Item("2026-11-12 11:16:22"),
        ]);

        Assert.Equal(2, _store.Merge(records));

        Assert.Equal(records, _store.GetAll("p1"));
    }

    [Fact]
    public void 再次合并相同记录_不新增()
    {
        var records = GachaRecordIds.Assign("p1", 1, GachaSamples.TenPull("2026-11-12 11:16:30"));
        _store.Merge(records);

        Assert.Equal(0, _store.Merge(records));
        Assert.Equal(10, _store.GetAll("p1").Count);
    }

    [Fact]
    public void 新拉取只有一部分_本地旧记录保留_只加新的()
    {
        var old = GachaSamples.Item("2026-05-17 22:57:19");
        var mid = GachaSamples.Item("2026-11-12 11:16:22");
        var latest = GachaSamples.Item("2026-11-17 02:04:43");
        _store.Merge(GachaRecordIds.Assign("p1", 1, [mid, old]));

        var added = _store.Merge(GachaRecordIds.Assign("p1", 1, [latest, mid]));

        Assert.Equal(1, added);
        Assert.Equal(3, _store.GetAll("p1").Count);
    }

    [Fact]
    public void 按时间和ID从旧到新读出()
    {
        _store.Merge(GachaRecordIds.Assign("p1", 2, [GachaSamples.Item("2026-11-12 11:16:30")]));
        _store.Merge(GachaRecordIds.Assign("p1", 1, [GachaSamples.Item("2026-11-12 11:16:30"), GachaSamples.Item("2026-10-01 00:00:00")]));

        var pools = _store.GetAll("p1").Select(r => r.PoolType);

        Assert.Equal(new[] { 1, 1, 2 }, pools);
    }

    [Fact]
    public void 不同玩家分开存()
    {
        var item = GachaSamples.Item("2026-11-12 11:16:30");
        _store.Merge(GachaRecordIds.Assign("p1", 1, [item]));
        _store.Merge(GachaRecordIds.Assign("p2", 1, [item]));

        Assert.Single(_store.GetAll("p1"));
        Assert.Single(_store.GetAll("p2"));
        Assert.Equal(new[] { "p1", "p2" }, _store.GetPlayerIds());
    }

    [Fact]
    public void 读出的时间是服务器时区()
    {
        _store.Merge(GachaRecordIds.Assign("p1", 1, [GachaSamples.Item("2026-11-12 11:16:30")]));

        var time = Assert.Single(_store.GetAll("p1")).Time;

        Assert.Equal(TimeSpan.FromHours(8), time.Offset);
        Assert.Equal(11, time.Hour);
    }
}