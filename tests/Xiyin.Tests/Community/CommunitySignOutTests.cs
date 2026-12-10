using Microsoft.Data.Sqlite;
using Xiyin.Core.Community;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class CommunitySignOutTests : IDisposable
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1795156615);
    private static readonly CommunityRole RoleA = new("u1", "r1", "a");
    private static readonly CommunityRole RoleB = new("u1", "r2", "b");
    private static readonly CommunityRole RoleC = new("u2", "r3", "c");

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly SqliteCommunityAccountStore _accounts;
    private readonly SqliteSignRecordStore _records;
    private readonly SqliteTowerRecordStore _towers;
    private readonly SqliteBriefingRecordStore _briefings;
    private readonly SqliteSnapshotStore _snapshots;
    private readonly AccessTokenCache _tokens = new(new ManualTimeProvider(Now));
    private readonly CommunitySignOut _signOut;

    public CommunitySignOutTests()
    {
        Directory.CreateDirectory(_root);
        var database = new XiyinDatabase(Path.Combine(_root, "data.db"));
        _accounts = new SqliteCommunityAccountStore(database, new PlainCredentialProtector());
        _records = new SqliteSignRecordStore(database);
        _towers = new SqliteTowerRecordStore(database);
        _briefings = new SqliteBriefingRecordStore(database);
        _snapshots = new SqliteSnapshotStore(database);
        _signOut = new CommunitySignOut(_accounts, _records, _towers, _briefings, _snapshots, _tokens);

        _accounts.SaveLogin([RoleA, RoleB], new CommunityCredential("t1", "d1"), Now);
        _accounts.SaveLogin([RoleC], new CommunityCredential("t2", "d2"), Now.AddMinutes(1));
        foreach (var role in new[] { RoleA, RoleB, RoleC })
        {
            _records.Merge(role, [new SignRecord("o-" + role.RoleId, "3", "星声", 20, "url", Now, 0)]);
            _towers.Save(role, TowerKind.Slash, Now, Now, true, "{}");
            _briefings.Save(role, new BriefingRecord(BriefingKind.Week, 202647, "w", Now, null, "{}"));
            _snapshots.Save(role, SnapshotKinds.Daily, "{}", Now);
            _tokens.Set(role, new AccessToken("at"));
        }
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void 退出_删除这个账号的所有角色_其他账号不受影响()
    {
        var result = _signOut.Run("u1", deleteRecords: false);

        Assert.Equal(2, result.Roles);
        Assert.Null(_accounts.GetCredential("u1"));
        Assert.Equal(new[] { "r3" }, _accounts.GetAll().Select(a => a.RoleId));
        Assert.True(_accounts.GetAll()[0].IsMain);
    }

    [Fact]
    public void 默认保留签到和深塔记录()
    {
        var result = _signOut.Run("u1", deleteRecords: false);

        Assert.Equal(0, result.SignRecords);
        Assert.Equal(0, result.TowerRecords);
        Assert.Equal(0, result.BriefingRecords);
        Assert.Single(_briefings.GetAll("u1", "r1", BriefingKind.Week));
        Assert.Single(_records.GetAll("u1", "r1"));
        Assert.Single(_towers.GetPeriods("u1", "r1", TowerKind.Slash));
    }

    [Fact]
    public void 勾选时删除签到和深塔记录_只删这个账号的()
    {
        var result = _signOut.Run("u1", deleteRecords: true);

        Assert.Equal(2, result.SignRecords);
        Assert.Equal(2, result.TowerRecords);
        Assert.Equal(2, result.BriefingRecords);
        Assert.Empty(_briefings.GetAll("u1", "r2", BriefingKind.Week));
        Assert.Single(_briefings.GetAll("u2", "r3", BriefingKind.Week));
        Assert.Empty(_records.GetAll("u1", "r1"));
        Assert.Empty(_towers.GetPeriods("u1", "r2", TowerKind.Slash));
        Assert.Single(_records.GetAll("u2", "r3"));
        Assert.Single(_towers.GetPeriods("u2", "r3", TowerKind.Slash));
    }

    [Fact]
    public void 数据快照和访问令牌总是清掉()
    {
        _signOut.Run("u1", deleteRecords: false);

        Assert.Null(_snapshots.Get("u1", "r1", SnapshotKinds.Daily));
        Assert.Null(_tokens.Get(RoleA));
        Assert.NotNull(_snapshots.Get("u2", "r3", SnapshotKinds.Daily));
        Assert.NotNull(_tokens.Get(RoleC));
    }
}
