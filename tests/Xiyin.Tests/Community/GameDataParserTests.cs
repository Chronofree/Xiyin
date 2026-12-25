using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class GameDataParserTests
{
    [Fact]
    public void 每日数据_各项都能读出()
    {
        var daily = GameDataParser.ReadDaily(GameDataSamples.Daily)!;

        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1795156615), daily.ServerTime);
        Assert.Equal(new DailyItem("结晶波片", 135, 240, DateTimeOffset.FromUnixTimeSeconds(1795194406)), daily.Energy);
        Assert.Equal(114, daily.StoreEnergy!.Current);
        Assert.Equal(480, daily.StoreEnergy.Total);
        Assert.Null(daily.StoreEnergy.ResetAt);
        Assert.Equal(100, daily.Liveness!.Total);
        Assert.Equal(70, daily.BattlePassLevel);
        Assert.Equal(12000, daily.BattlePassWeek!.Total);
        Assert.Equal(3, daily.Weekly!.Total);
        Assert.Equal("千道门扉的异想", daily.WeeklyRouge!.Name);
        Assert.Equal("周度游历", daily.WeeklyFrame!.Name);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1796587200), daily.Tower!.ResetAt);
        Assert.Equal(10823, daily.NewTower!.Current);
        Assert.Equal(3, daily.SlashTower!.Current);
    }

    [Fact]
    public void 每日数据_缺少的项为null()
    {
        var daily = GameDataParser.ReadDaily("""{"serverTime":1,"energyData":{"cur":1,"total":2}}""")!;

        Assert.Equal(1, daily.Energy!.Current);
        Assert.Equal("", daily.Energy.Name);
        Assert.Null(daily.Liveness);
        Assert.Null(daily.BattlePassLevel);
    }

    [Theory]
    [InlineData("\"https://example.com/energy.png\"", "https://example.com/energy.png")]
    [InlineData("\"http://example.com/energy.png\"", null)]
    [InlineData("\"\"", null)]
    [InlineData("null", null)]
    public void 每日数据_图片地址只要https(string img, string? expected)
    {
        var json = "{\"serverTime\":1,\"energyData\":{\"cur\":1,\"total\":2,\"img\":" + img + "}}";

        Assert.Equal(expected, GameDataParser.ReadDaily(json)!.Energy!.ImageUrl);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"energyData":{}}""")]
    public void 每日数据_格式不对_null(string json)
    {
        Assert.Null(GameDataParser.ReadDaily(json));
    }

    [Fact]
    public void 基本数据_宝箱用游戏里的那组()
    {
        var data = GameDataParser.ReadBase(GameDataSamples.Base)!;

        Assert.Equal(80, data.Level);
        Assert.Equal(8, data.WorldLevel);
        Assert.Equal(714, data.ActiveDays);
        Assert.Equal(850, data.AchievementCount);
        Assert.Equal(new[] { 839, 947, 426, 101 }, data.TreasureBoxes.Select(b => b.Count));
        Assert.Equal("朴素奇藏箱", data.TreasureBoxes[0].Name);
        Assert.Equal(new[] { 193, 175, 175 }, data.PhantomBoxes.Select(b => b.Count));
    }

    [Fact]
    public void 基本数据_没有宝箱列表_空列表()
    {
        var data = GameDataParser.ReadBase("""{"level":1}""")!;

        Assert.Empty(data.TreasureBoxes);
        Assert.Empty(data.PhantomBoxes);
        Assert.Null(GameDataParser.ReadBase("oops"));
    }
}
