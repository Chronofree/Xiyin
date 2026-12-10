using System.Text;
using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaExchangeTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void 写出再读回_记录不变()
    {
        var records = Sample();

        var parsed = GachaExchange.Parse(Write(records));

        Assert.True(parsed.Succeeded);
        var player = Assert.Single(parsed.Players);
        Assert.Equal("100000001", player.PlayerId);
        Assert.Equal(records, player.Records);
    }

    [Fact]
    public void 写出_头部信息_值都是字符串_中文不转义()
    {
        var json = Write(Sample());

        Assert.Contains("\"export_app\": \"Xiyin\"", json);
        Assert.Contains("\"export_app_version\": \"0.2.0\"", json);
        Assert.Contains("\"version\": \"v1.0\"", json);
        Assert.Contains("\"timezone\": 8", json);
        Assert.Contains("\"gacha_type\": \"1\"", json);
        Assert.Contains("\"rank_type\": \"5\"", json);
        Assert.Contains("\"name\": \"莉莉\"", json);
        Assert.Contains("\"time\": \"2026-11-12 11:16:30\"", json);
    }

    [Fact]
    public void 写出_从旧到新()
    {
        var json = Write(Sample());

        Assert.True(json.IndexOf("11:16:22", StringComparison.Ordinal) < json.IndexOf("11:16:30", StringComparison.Ordinal));
    }

    [Fact]
    public void 读入_数字形式的字段也接受_count可以省略()
    {
        var parsed = GachaExchange.Parse(JsonFile("""
            {"id":"17944533900101","gacha_type":1,"time":"2026-11-12 11:16:30","item_id":1512,"name":"莉莉","item_type":"角色","rank_type":5}
            """));

        var record = Assert.Single(Assert.Single(parsed.Players).Records);
        Assert.Equal("1512", record.ItemId);
        Assert.Equal(5, record.Rank);
        Assert.Equal(1, record.Count);
    }

    [Fact]
    public void 读入_按文件的时区换算到服务器时间()
    {
        var parsed = GachaExchange.Parse(JsonFile(
            """{"id":"17944533900101","gacha_type":"1","time":"2026-11-12 03:16:30","item_id":"1512","name":"莉莉","item_type":"角色","rank_type":"5"}""",
            timezone: 0));

        var record = Assert.Single(Assert.Single(parsed.Players).Records);
        Assert.Equal(11, record.Time.Hour);
        Assert.Equal(TimeSpan.FromHours(8), record.Time.Offset);
    }

    [Fact]
    public void 读入_多个账号()
    {
        var json = """
            {"wuwa":[
              {"uid":"1","list":[]},
              {"uid":"2","list":[{"id":"17944533900101","gacha_type":"1","time":"2026-11-12 11:16:30","item_id":"1512","name":"莉莉","item_type":"角色","rank_type":"5"}]}
            ]}
            """;

        var parsed = GachaExchange.Parse(json);

        Assert.Equal(new[] { "1", "2" }, parsed.Players.Select(p => p.PlayerId));
        Assert.Equal("2", Assert.Single(parsed.Players[1].Records).PlayerId);
    }

    [Theory]
    [InlineData("不是 JSON", GachaExchangeError.InvalidJson)]
    [InlineData("""{"info":{}}""", GachaExchangeError.NoWuwaSection)]
    [InlineData("""{"wuwa":[]}""", GachaExchangeError.NoWuwaSection)]
    [InlineData("""{"hk4e":[{"uid":"1","list":[]}]}""", GachaExchangeError.NoWuwaSection)]
    [InlineData("""{"wuwa":[{"list":[]}]}""", GachaExchangeError.InvalidPlayer)]
    [InlineData("""{"wuwa":[{"uid":"1","timezone":20,"list":[]}]}""", GachaExchangeError.InvalidPlayer)]
    public void 文件结构不对(string json, GachaExchangeError expected)
    {
        var parsed = GachaExchange.Parse(json);

        Assert.False(parsed.Succeeded);
        Assert.Equal(expected, parsed.Error);
        Assert.Empty(parsed.Players);
    }

    [Fact]
    public void 第二条缺字段_指出位置和字段()
    {
        var parsed = GachaExchange.Parse(JsonFile(
            """{"id":"17944533900101","gacha_type":"1","time":"2026-11-12 11:16:30","item_id":"1512","name":"莉莉","item_type":"角色","rank_type":"5"}""",
            """{"id":"17944533900102","gacha_type":"1","time":"2026-11-12 11:16:30","item_id":"1512","item_type":"角色","rank_type":"5"}"""));

        Assert.Equal(GachaExchangeError.InvalidRecord, parsed.Error);
        Assert.Equal(1, parsed.PlayerIndex);
        Assert.Equal(2, parsed.RecordIndex);
        Assert.Equal("缺少 name", parsed.Detail);
    }

    [Theory]
    [InlineData("\"gacha_type\":\"abc\"", "gacha_type 不是 1 到 99 的整数")]
    [InlineData("\"time\":\"2026/11/12 11:16:30\"", "time 的格式应为 yyyy-MM-dd HH:mm:ss")]
    [InlineData("\"rank_type\":\"6\"", "rank_type 不是 1 到 5 的整数")]
    [InlineData("\"count\":\"0\"", "count 不是正整数")]
    public void 字段值不对_说明原因(string replacement, string reason)
    {
        var fields = new Dictionary<string, string>
        {
            ["id"] = "\"id\":\"17944533900101\"",
            ["gacha_type"] = "\"gacha_type\":\"1\"",
            ["time"] = "\"time\":\"2026-11-12 11:16:30\"",
            ["item_id"] = "\"item_id\":\"1512\"",
            ["name"] = "\"name\":\"莉莉\"",
            ["item_type"] = "\"item_type\":\"角色\"",
            ["rank_type"] = "\"rank_type\":\"5\"",
            ["count"] = "\"count\":\"1\"",
        };
        var key = replacement[1..replacement.IndexOf('"', 1)];
        fields[key] = replacement;

        var parsed = GachaExchange.Parse(JsonFile("{" + string.Join(",", fields.Values) + "}"));

        Assert.Equal(GachaExchangeError.InvalidRecord, parsed.Error);
        Assert.Equal(reason, parsed.Detail);
    }

    [Theory]
    [InlineData("17944533900201")]
    [InlineData("17944533910101")]
    [InlineData("17944533900100")]
    [InlineData("1794453390010")]
    public void ID与时间或卡池类型对不上_整个文件不导入(string id)
    {
        var parsed = GachaExchange.Parse(JsonFile(
            $$"""{"id":"{{id}}","gacha_type":"1","time":"2026-11-12 11:16:30","item_id":"1512","name":"莉莉","item_type":"角色","rank_type":"5"}"""));

        Assert.Equal(GachaExchangeError.IdMismatch, parsed.Error);
        Assert.Equal(1, parsed.RecordIndex);
        Assert.Empty(parsed.Players);
    }

    private static List<GachaRecord> Sample() =>
        GachaRecordIds.Assign("100000001", 1,
        [
            GachaSamples.Item("2026-11-12 11:16:30", "莉莉", "1512", "角色", 5),
            GachaSamples.Item("2026-11-12 11:16:22"),
        ]).ToList();

    private static string Write(IReadOnlyList<GachaRecord> records) =>
        Encoding.UTF8.GetString(GachaExchange.Write(new GachaExchangePlayer("100000001", records), Now, "0.2.0"));

    private static string JsonFile(string item, int timezone = 8) =>
        $$"""{"info":{"version":"v1.0"},"wuwa":[{"uid":"100000001","timezone":{{timezone}},"list":[{{item}}]}]}""";

    private static string JsonFile(string first, string second) =>
        $$"""{"info":{"version":"v1.0"},"wuwa":[{"uid":"100000001","timezone":8,"list":[{{first}},{{second}}]}]}""";
}