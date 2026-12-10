using Microsoft.Data.Sqlite;
using Xiyin.Core.Community;
using Xiyin.Core.Storage;

namespace Xiyin.Tests.Community;

public sealed class TowerRecordStoreTests : IDisposable
{
    private static readonly CommunityRole RoleA = new("u1", "r1", "a");
    private static readonly CommunityRole RoleB = new("u2", "r2", "b");
    private static readonly DateTimeOffset End1 = DateTimeOffset.FromUnixTimeSeconds(1794427200);
    private static readonly DateTimeOffset End2 = DateTimeOffset.FromUnixTimeSeconds(1796587200);
    private static readonly DateTimeOffset Time = DateTimeOffset.FromUnixTimeSeconds(1795156615);

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly SqliteTowerRecordStore _store;

    public TowerRecordStoreTests()
    {
        Directory.CreateDirectory(_root);
        _store = new SqliteTowerRecordStore(new XiyinDatabase(Path.Combine(_root, "data.db")));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void 保存后读回_没有时为null()
    {
        Assert.Null(_store.Get("u1", "r1", TowerKind.Slash, End1));

        _store.Save(RoleA, TowerKind.Slash, End1, Time, hasRecord: true, "{\"a\":1}");

        Assert.Equal(new TowerRecord(TowerKind.Slash, End1, Time, true, "{\"a\":1}"), _store.Get("u1", "r1", TowerKind.Slash, End1));
        Assert.Null(_store.Get("u1", "r1", TowerKind.Matrix, End1));
    }

    [Fact]
    public void 同一期只留最新一份()
    {
        _store.Save(RoleA, TowerKind.Adversity, End1, Time, hasRecord: false, "{\"v\":1}");
        _store.Save(RoleA, TowerKind.Adversity, End1, Time.AddDays(1), hasRecord: true, "{\"v\":2}");

        var period = Assert.Single(_store.GetPeriods("u1", "r1", TowerKind.Adversity));
        Assert.Equal(Time.AddDays(1), period.FetchedAt);
        Assert.True(period.HasRecord);
        Assert.Equal("{\"v\":2}", _store.Get("u1", "r1", TowerKind.Adversity, End1)!.Json);
    }

    [Fact]
    public void 期数按结束时间从晚到早_只列这个角色这一种()
    {
        _store.Save(RoleA, TowerKind.Matrix, End1, Time, true, "{}");
        _store.Save(RoleA, TowerKind.Matrix, End2, Time, false, "{}");
        _store.Save(RoleA, TowerKind.Slash, End1, Time, true, "{}");
        _store.Save(RoleB, TowerKind.Matrix, End1, Time, true, "{}");

        var periods = _store.GetPeriods("u1", "r1", TowerKind.Matrix);

        Assert.Equal(new[] { End2, End1 }, periods.Select(p => p.EndAt));
        Assert.Equal(new[] { false, true }, periods.Select(p => p.HasRecord));
    }

    [Fact]
    public void 最近一次取到的时间_三种里最晚的()
    {
        Assert.Null(_store.GetLastFetched("u1", "r1"));

        _store.Save(RoleA, TowerKind.Adversity, End1, Time, true, "{}");
        _store.Save(RoleA, TowerKind.Slash, End2, Time.AddMinutes(5), true, "{}");
        _store.Save(RoleB, TowerKind.Slash, End2, Time.AddDays(1), true, "{}");

        Assert.Equal(Time.AddMinutes(5), _store.GetLastFetched("u1", "r1"));
    }

    [Fact]
    public void 删除账号_只删这个账号的()
    {
        _store.Save(RoleA, TowerKind.Adversity, End1, Time, true, "{}");
        _store.Save(RoleA, TowerKind.Slash, End1, Time, true, "{}");
        _store.Save(RoleB, TowerKind.Slash, End1, Time, true, "{}");

        Assert.Equal(2, _store.DeleteUser("u1"));
        Assert.Empty(_store.GetPeriods("u1", "r1", TowerKind.Slash));
        Assert.Single(_store.GetPeriods("u2", "r2", TowerKind.Slash));
    }
}
