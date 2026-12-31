using Microsoft.Data.Sqlite;
using Xiyin.Core.Community;
using Xiyin.Core.Storage;
using Xiyin.Core.Todo;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class TowerTodoSourceTests : IDisposable
{
    private static readonly TimeSpan Cn = TimeSpan.FromHours(8);

    // 冥歌海墟 11月23日 4:00 结束；逆境深塔 12月7日 4:00 结束
    private static readonly DateTimeOffset SlashEnd = new(2026, 11, 23, 4, 0, 0, Cn);
    private static readonly DateTimeOffset AdversityEnd = new(2026, 12, 7, 4, 0, 0, Cn);
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 12, 0, 0, Cn);

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly SqliteCommunityAccountStore _accounts;
    private readonly SqliteSnapshotStore _snapshots;
    private readonly SqliteTowerRecordStore _towers;
    private readonly InMemorySettingStore _settings = new();
    private readonly ManualTimeProvider _time = new(Now);
    private readonly TodoService _service;

    public TowerTodoSourceTests()
    {
        Directory.CreateDirectory(_root);
        var database = new XiyinDatabase(Path.Combine(_root, "data.db"));
        _accounts = new SqliteCommunityAccountStore(database, new PlainCredentialProtector());
        _snapshots = new SqliteSnapshotStore(database);
        _towers = new SqliteTowerRecordStore(database);
        var api = new FakeCommunityApi();
        var cache = new AccessTokenCache(_time);
        var data = new CommunityDataService(_accounts, api, new AccessTokenProvider(api, cache), cache, _snapshots, _time);
        _service = new TodoService([new TowerTodoSource(_accounts, data, _towers)], new FakeRedeemService(), new TodoSettings(_settings), _settings, _time);

        _accounts.SaveLogin([new CommunityRole("u1", "r1", "甲")], new CommunityCredential("t", "d"), Now);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private static DailyData Daily(int tower, int slash) => new(
        Now, null, null, null, null, null, null, null, null,
        new DailyItem("逆境深塔·深境区", tower, 36, AdversityEnd),
        new DailyItem("终焉矩阵", 10823, 0, null),
        new DailyItem("冥歌海墟", slash, 3, SlashEnd));

    private static string DailyJson(int slash) =>
        $$"""
        {"serverTime":1795156615,
         "towerData":{"name":"逆境深塔","cur":36,"total":36,"refreshTimeStamp":{{AdversityEnd.ToUnixTimeSeconds()}}},
         "slashTowerData":{"name":"冥歌海墟","cur":{{slash}},"total":3,"refreshTimeStamp":{{SlashEnd.ToUnixTimeSeconds()}}} }
        """;

    private static TowerRecord Matrix(DateTimeOffset end, int reward) =>
        new(TowerKind.Matrix, end, Now, true, $$"""{"isUnlock":true,"endTime":1,"reward":{{reward}},"totalReward":11,"modeDetails":[]}""");

    [Fact]
    public void 剩不到2天且没打满_提醒()
    {
        var items = TowerTodoSource.Due((Daily(tower: 30, slash: 2), true), null, Now);

        var item = Assert.Single(items);
        Assert.Equal("冥歌海墟", item.Name);
        Assert.True(item is { IsSoon: true, CanRemind: true, CanMarkDone: false });
        Assert.Equal(2.0 / 3, item.Ratio);
        Assert.Equal(SlashEnd, item.EndAt);
        Assert.Equal("2/3", item.Progress);
    }

    [Fact]
    public void 打满了或还早_不提醒()
    {
        Assert.Empty(TowerTodoSource.Due((Daily(tower: 30, slash: 3), true), null, Now));
        Assert.Empty(TowerTodoSource.Due((Daily(tower: 30, slash: 2), true), null, SlashEnd.AddDays(-3)));
        Assert.Empty(TowerTodoSource.Due((Daily(tower: 30, slash: 2), true), null, SlashEnd));
    }

    [Fact]
    public void 矩阵看奖励进度()
    {
        var end = Now.AddDays(1);

        var item = Assert.Single(TowerTodoSource.Due(null, Matrix(end, reward: 9), Now));
        Assert.Equal("奖励 9/11", item.Progress);
        Assert.Empty(TowerTodoSource.Due(null, Matrix(end, reward: 11), Now));
        Assert.Empty(TowerTodoSource.Due(null, Matrix(Now.AddDays(5), reward: 9), Now));
    }

    [Fact]
    public void 服务_每期每种只提醒一次()
    {
        _snapshots.Save(new CommunityRole("u1", "r1", "甲"), SnapshotKinds.Daily, DailyJson(slash: 2), Now.AddMinutes(-5));

        Assert.NotNull(_service.Check());
        Assert.Null(_service.Check());
        Assert.Equal($"slash:{SlashEnd.ToUnixTimeSeconds()}", _settings.Get(SettingKeys.TodoReminded));
    }

    // 设置里的名字和内容都是旧版本写的，不能改
    [Fact]
    public void 旧版本提醒过的_更新后不再提醒()
    {
        _snapshots.Save(new CommunityRole("u1", "r1", "甲"), SnapshotKinds.Daily, DailyJson(slash: 2), Now.AddMinutes(-5));
        _settings.Set("community.tower.reminded", $"matrix:1790000000,slash:{SlashEnd.ToUnixTimeSeconds()}");

        Assert.Null(_service.Check());
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(25, 0)]
    public void 服务_每日数据超过半小时_列出但不提醒_超过一天不列出(int hours, int listed)
    {
        _snapshots.Save(new CommunityRole("u1", "r1", "甲"), SnapshotKinds.Daily, DailyJson(slash: 2), Now.AddHours(-hours));

        Assert.Equal(listed, _service.GetList().SoonCount);
        Assert.Null(_service.Check());
        Assert.Null(_settings.Get(SettingKeys.TodoReminded));
    }

    [Fact]
    public void 服务_矩阵用最新一期的记录()
    {
        var role = new CommunityRole("u1", "r1", "甲");
        _towers.Save(role, TowerKind.Matrix, Now.AddDays(-27), Now.AddDays(-28), true, Matrix(Now.AddDays(-27), 3).Json);
        _towers.Save(role, TowerKind.Matrix, Now.AddDays(1), Now.AddHours(-3), true, Matrix(Now.AddDays(1), 9).Json);

        var notice = _service.Check();

        Assert.NotNull(notice);
        Assert.Contains("终焉矩阵 奖励 9/11", notice.Notice.Text);
    }

    [Fact]
    public void 服务_登录失效或没有账号不提醒()
    {
        _snapshots.Save(new CommunityRole("u1", "r1", "甲"), SnapshotKinds.Daily, DailyJson(slash: 2), Now);
        _accounts.MarkLoginExpired("u1");

        Assert.Null(_service.Check());
    }
}
