using Microsoft.Data.Sqlite;
using Xiyin.Core.Community;
using Xiyin.Core.Storage;

namespace Xiyin.Tests.Community;

public sealed class SnapshotStoreTests : IDisposable
{
    private static readonly CommunityRole RoleA = new("u1", "r1", "a");
    private static readonly CommunityRole RoleB = new("u2", "r2", "b");
    private static readonly DateTimeOffset Time = DateTimeOffset.FromUnixTimeSeconds(1795156615);

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly SqliteSnapshotStore _store;

    public SnapshotStoreTests()
    {
        Directory.CreateDirectory(_root);
        _store = new SqliteSnapshotStore(new XiyinDatabase(Path.Combine(_root, "data.db")));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void 保存后读回_没有时为null()
    {
        Assert.Null(_store.Get("u1", "r1", SnapshotKinds.Daily));

        _store.Save(RoleA, SnapshotKinds.Daily, "{\"a\":1}", Time);

        Assert.Equal(new Snapshot("{\"a\":1}", Time), _store.Get("u1", "r1", SnapshotKinds.Daily));
        Assert.Null(_store.Get("u1", "r1", SnapshotKinds.Base));
    }

    [Fact]
    public void 再次保存_覆盖为最新()
    {
        _store.Save(RoleA, SnapshotKinds.Daily, "old", Time);
        _store.Save(RoleA, SnapshotKinds.Daily, "new", Time.AddMinutes(10));

        Assert.Equal(new Snapshot("new", Time.AddMinutes(10)), _store.Get("u1", "r1", SnapshotKinds.Daily));
    }

    [Fact]
    public void 删除账号_只删这个账号的()
    {
        _store.Save(RoleA, SnapshotKinds.Daily, "a", Time);
        _store.Save(RoleA, SnapshotKinds.Base, "b", Time);
        _store.Save(RoleB, SnapshotKinds.Daily, "c", Time);

        Assert.Equal(2, _store.DeleteUser("u1"));
        Assert.Null(_store.Get("u1", "r1", SnapshotKinds.Daily));
        Assert.NotNull(_store.Get("u2", "r2", SnapshotKinds.Daily));
    }
}
