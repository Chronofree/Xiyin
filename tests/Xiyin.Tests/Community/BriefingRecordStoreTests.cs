using Microsoft.Data.Sqlite;
using Xiyin.Core.Community;
using Xiyin.Core.Storage;

namespace Xiyin.Tests.Community;

public sealed class BriefingRecordStoreTests : IDisposable
{
    private static readonly CommunityRole RoleA = new("u1", "r1", "a");
    private static readonly CommunityRole RoleB = new("u2", "r2", "b");
    private static readonly DateTimeOffset Time = DateTimeOffset.FromUnixTimeSeconds(1795156615);

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly SqliteBriefingRecordStore _store;

    public BriefingRecordStoreTests()
    {
        Directory.CreateDirectory(_root);
        _store = new SqliteBriefingRecordStore(new XiyinDatabase(Path.Combine(_root, "data.db")));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private static BriefingRecord Record(BriefingKind kind, int index, DateTimeOffset fetched, DateTimeOffset? closed = null, string json = "{}") =>
        new(kind, index, "t" + index, fetched, closed, json);

    [Fact]
    public void 保存后读回_没有时为null()
    {
        Assert.Null(_store.Get("u1", "r1", BriefingKind.Week, 202647));

        var record = Record(BriefingKind.Week, 202647, Time, Time.AddHours(-1), "{\"a\":1}");
        _store.Save(RoleA, record);

        Assert.Equal(record, _store.Get("u1", "r1", BriefingKind.Week, 202647));
        Assert.Null(_store.Get("u1", "r1", BriefingKind.Month, 202647));
    }

    [Fact]
    public void 同一期覆盖_结束时间可以为空()
    {
        _store.Save(RoleA, Record(BriefingKind.Month, 202611, Time));
        _store.Save(RoleA, Record(BriefingKind.Month, 202611, Time.AddDays(1), json: "{\"v\":2}"));

        var saved = Assert.Single(_store.GetAll("u1", "r1", BriefingKind.Month));
        Assert.Equal(Time.AddDays(1), saved.FetchedAt);
        Assert.Null(saved.ClosedAt);
        Assert.Equal("{\"v\":2}", saved.Json);
    }

    [Fact]
    public void 全部_从新到旧_只列这个角色这一种()
    {
        _store.Save(RoleA, Record(BriefingKind.Week, 202645, Time));
        _store.Save(RoleA, Record(BriefingKind.Week, 202647, Time));
        _store.Save(RoleA, Record(BriefingKind.Month, 202611, Time));
        _store.Save(RoleB, Record(BriefingKind.Week, 202646, Time));

        Assert.Equal(new[] { 202647, 202645 }, _store.GetAll("u1", "r1", BriefingKind.Week).Select(r => r.Index));
    }

    [Fact]
    public void 最近一次取到的时间和删除账号()
    {
        Assert.Null(_store.GetLastFetched("u1", "r1"));

        _store.Save(RoleA, Record(BriefingKind.Week, 202647, Time));
        _store.Save(RoleA, Record(BriefingKind.Version, 30800, Time.AddMinutes(5)));
        _store.Save(RoleB, Record(BriefingKind.Week, 202647, Time.AddDays(1)));

        Assert.Equal(Time.AddMinutes(5), _store.GetLastFetched("u1", "r1"));
        Assert.Equal(2, _store.DeleteUser("u1"));
        Assert.Empty(_store.GetAll("u1", "r1", BriefingKind.Week));
        Assert.Single(_store.GetAll("u2", "r2", BriefingKind.Week));
    }

    [Fact]
    public void 最终结果_结束6小时以后取到的才算()
    {
        Assert.False(Record(BriefingKind.Week, 1, Time).Final);
        Assert.False(Record(BriefingKind.Week, 1, Time, closed: Time.AddHours(-5)).Final);
        Assert.True(Record(BriefingKind.Week, 1, Time, closed: Time.AddHours(-6)).Final);
        Assert.True(Record(BriefingKind.Week, 1, Time, closed: DateTimeOffset.UnixEpoch).Final);
    }
}
