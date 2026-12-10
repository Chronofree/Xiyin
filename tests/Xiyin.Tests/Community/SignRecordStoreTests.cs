using Microsoft.Data.Sqlite;
using Xiyin.Core.Community;
using Xiyin.Core.Storage;

namespace Xiyin.Tests.Community;

public sealed class SignRecordStoreTests : IDisposable
{
    private static readonly CommunityRole RoleA = new("u1", "r1", "a");
    private static readonly CommunityRole RoleB = new("u1", "r2", "b");
    private static readonly CommunityRole RoleC = new("u2", "r3", "c");

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly SqliteSignRecordStore _store;

    public SignRecordStoreTests()
    {
        Directory.CreateDirectory(_root);
        _store = new SqliteSignRecordStore(new XiyinDatabase(Path.Combine(_root, "data.db")));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private static SignRecord Record(string order, int day, string name = "星声") =>
        new(order, "3", name, 20, "url", new DateTimeOffset(2026, 11, day, 1, 3, 42, TimeSpan.FromHours(8)), 0);

    [Fact]
    public void 保存后读回_从新到旧_时间是东八区()
    {
        _store.Merge(RoleA, [Record("o1", 18), Record("o2", 20)]);

        var all = _store.GetAll("u1", "r1");

        Assert.Equal(new[] { "o2", "o1" }, all.Select(r => r.OrderCode));
        Assert.Equal(Record("o2", 20), all[0]);
        Assert.Equal(TimeSpan.FromHours(8), all[0].Time.Offset);
    }

    [Fact]
    public void 按记录编号去重_只加新的()
    {
        _store.Merge(RoleA, [Record("o1", 18), Record("o2", 19)]);

        Assert.Equal(1, _store.Merge(RoleA, [Record("o2", 19), Record("o3", 20)]));
        Assert.Equal(3, _store.GetAll("u1", "r1").Count);
    }

    [Fact]
    public void 不同角色分开存()
    {
        _store.Merge(RoleA, [Record("o1", 18)]);
        _store.Merge(RoleB, [Record("o1", 18)]);

        Assert.Single(_store.GetAll("u1", "r1"));
        Assert.Single(_store.GetAll("u1", "r2"));
        Assert.Empty(_store.GetAll("u2", "r3"));
    }

    [Fact]
    public void 删除账号_只删这个账号的记录()
    {
        _store.Merge(RoleA, [Record("o1", 18)]);
        _store.Merge(RoleB, [Record("o2", 18)]);
        _store.Merge(RoleC, [Record("o3", 18)]);

        Assert.Equal(2, _store.DeleteUser("u1"));
        Assert.Empty(_store.GetAll("u1", "r1"));
        Assert.Single(_store.GetAll("u2", "r3"));
    }
}
