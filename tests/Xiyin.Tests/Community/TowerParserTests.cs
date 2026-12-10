using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class TowerParserTests
{
    private static readonly TimeSpan Cn = TimeSpan.FromHours(8);

    [Fact]
    public void 结束时间_取到的时间加剩余时间_取整到小时()
    {
        Assert.Equal(new DateTimeOffset(2026, 12, 7, 4, 0, 0, Cn), TowerPeriods.EndOf(TowerSamples.FetchedAt, 1430574539));
        Assert.Equal(new DateTimeOffset(2026, 11, 12, 4, 0, 0, Cn), TowerPeriods.EndOf(TowerSamples.FetchedAt, -728961688));
        Assert.Equal(new DateTimeOffset(2026, 11, 23, 4, 0, 0, Cn), TowerPeriods.EndOf(TowerSamples.FetchedAt, 220972703));
    }

    [Fact]
    public void 结束时间_差半小时以内都算同一期()
    {
        var end = new DateTimeOffset(2026, 11, 23, 4, 0, 0, Cn);
        var fetched = new DateTimeOffset(2026, 11, 20, 10, 0, 0, Cn);
        var exact = (long)(end - fetched).TotalMilliseconds;

        Assert.Equal(end, TowerPeriods.EndOf(fetched, exact - 29 * 60_000));
        Assert.Equal(end, TowerPeriods.EndOf(fetched, exact + 29 * 60_000));
        Assert.Equal(end, TowerPeriods.EndOf(fetched.AddSeconds(3), exact));
    }

    [Fact]
    public void 逆境深塔_深境区在最前_其余从高到低_层按顺序()
    {
        var data = TowerParser.ReadAdversity(TowerSamples.Adversity)!;

        Assert.True(data.Unlocked);
        Assert.Equal(new[] { 3, 4, 1 }, data.Difficulties.Select(d => d.Id));
        var deep = data.Difficulties[0];
        Assert.Equal("深境区", deep.Name);
        Assert.Equal(new[] { "残响之塔", "回音之塔" }, deep.Areas.Select(a => a.Name));
        Assert.Equal(18, deep.Star);
        Assert.Equal(24, deep.MaxStar);

        var floors = data.Difficulties[2].Areas[0].Floors;
        Assert.Equal(new[] { 1, 2 }, floors.Select(f => f.Floor));
        Assert.Equal(new TowerRole(1304, "https://example.com/1304.png"), Assert.Single(floors[0].Roles));
        Assert.Empty(floors[1].Roles);
    }

    [Fact]
    public void 终焉矩阵_模式按编号_队伍和增益()
    {
        var data = TowerParser.ReadMatrix(TowerSamples.Matrix)!;

        Assert.Equal(8, data.CycleId);
        Assert.Equal(11, data.Reward);
        Assert.Equal(new DateTimeOffset(2026, 7, 10, 4, 0, 0, Cn), data.SeasonBegin);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 4, 0, 0, Cn), data.SeasonEnd);
        Assert.Equal(new[] { "稳态协议", "奇点扩张" }, data.Modes.Select(m => m.Name));

        var mode = data.Modes[1];
        Assert.Equal(64769, mode.Score);
        Assert.Equal(7, mode.Rank);
        var team = Assert.Single(mode.Teams);
        Assert.Equal(7961, team.Score);
        Assert.Equal(1409, Assert.Single(team.Roles).RoleId);
        Assert.Equal(new TowerBuff(34, "异常效应强化", "https://example.com/b34.png", "说明"), Assert.Single(team.Buffs));
    }

    [Fact]
    public void 冥歌海墟_难度和挑战按编号_没有评级时为空()
    {
        var data = TowerParser.ReadSlash(TowerSamples.Slash)!;

        Assert.Equal(new[] { 0, 1 }, data.Difficulties.Select(d => d.Id));
        var first = data.Difficulties[0];
        Assert.Equal(1730, first.Score);
        Assert.Equal(9600, first.MaxScore);
        var challenge = Assert.Single(first.Challenges);
        Assert.Equal("S", challenge.Rank);
        Assert.Equal(new[] { 870, 860 }, challenge.Halves.Select(h => h.Score));
        Assert.Equal("遗落令旗-布道", challenge.Halves[0].BuffName);
        Assert.Empty(challenge.Halves[1].Roles);

        Assert.Equal(new[] { 7, 8 }, data.Difficulties[1].Challenges.Select(c => c.Id));
        Assert.Equal("", data.Difficulties[1].Challenges[0].Rank);
    }

    [Theory]
    [InlineData(TowerKind.Adversity, 1430574539L)]
    [InlineData(TowerKind.Matrix, -728961688L)]
    [InlineData(TowerKind.Slash, 220972703L)]
    public void 期数信息_矩阵用endTime_其余用seasonEndTime(TowerKind kind, long remaining)
    {
        var info = TowerParser.ReadPeriod(kind, TowerSamples.For(kind))!;

        Assert.True(info.Unlocked);
        Assert.Equal(remaining, info.RemainingMs);
        Assert.True(info.HasRecord);
    }

    [Fact]
    public void 没有成绩_HasRecord为false()
    {
        const string json = """{"isUnlock":true,"seasonEndTime":1000,"difficultyList":[{"difficulty":3,"towerAreaList":[{"areaId":1,"star":0,"maxStar":12,"floorList":[]}]}]}""";

        Assert.False(TowerParser.ReadPeriod(TowerKind.Adversity, json)!.HasRecord);
    }

    [Theory]
    [InlineData(TowerKind.Adversity)]
    [InlineData(TowerKind.Matrix)]
    [InlineData(TowerKind.Slash)]
    public void 没解锁_没有剩余时间(TowerKind kind)
    {
        var info = TowerParser.ReadPeriod(kind, TowerSamples.Locked)!;

        Assert.False(info.Unlocked);
        Assert.Null(info.RemainingMs);
        Assert.False(info.HasRecord);
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{")]
    public void JSON不对_返回null(string json)
    {
        Assert.Null(TowerParser.ReadPeriod(TowerKind.Slash, json));
        Assert.Null(TowerParser.ReadAdversity(json));
    }

    [Fact]
    public void 数字写成字符串也能读()
    {
        const string json = """{"isUnlock":true,"seasonEndTime":"5000","difficultyList":[]}""";

        Assert.Equal(5000L, TowerParser.ReadPeriod(TowerKind.Slash, json)!.RemainingMs);
    }

    [Fact]
    public void 种类名字可以来回转换()
    {
        foreach (var kind in TowerKinds.All)
        {
            Assert.Equal(kind, TowerKinds.FromKey(TowerKinds.Key(kind)));
        }

        Assert.Null(TowerKinds.FromKey("tower"));
        Assert.Equal(new[] { "逆境深塔", "终焉矩阵", "冥歌海墟" }, TowerKinds.All.Select(TowerKinds.Name));
    }
}
