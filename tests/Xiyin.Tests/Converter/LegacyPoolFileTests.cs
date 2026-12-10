using Xiyin.Converter;
using Xiyin.Core.Gacha;
using Xiyin.Tests.Gacha;

namespace Xiyin.Tests.Converter;

public sealed class LegacyPoolFileTests
{
    private static readonly GachaCatalog Catalog = GachaCatalogProvider.LoadBuiltIn();

    private const string Sample = """
        {
          "角色活动唤取" : [ {
            "cardPoolType" : "角色精准调谐", "resourceId" : 1512, "qualityLevel" : 5,
            "resourceType" : "角色", "name" : "莉莉", "count" : 1, "time" : "2026-11-12 11:16:30"
          }, {
            "cardPoolType" : "角色精准调谐", "resourceId" : 21040023, "qualityLevel" : 3,
            "resourceType" : "武器", "name" : "源能臂铠·测肆", "count" : 1, "time" : "2026-11-12 11:16:30"
          }, {
            "cardPoolType" : "角色精准调谐", "resourceId" : 21010043, "qualityLevel" : 3,
            "resourceType" : "武器", "name" : "远行者长刃·辟路", "count" : 1, "time" : "2026-11-12 11:16:22"
          } ],
          "新手唤取" : [ ],
          "新手自选唤取" : [ {
            "cardPoolType" : "6", "resourceId" : 21040013, "qualityLevel" : 3,
            "resourceType" : "武器", "name" : "暗夜臂铠·夜芒", "count" : 1, "time" : "2025-04-23 22:44:40"
          } ]
        }
        """;

    [Fact]
    public void 卡池名称对应类型_空卡池条数为0()
    {
        var conversion = LegacyPoolFile.Convert("100000001", Sample, Catalog);

        Assert.Equal(
            new[] { (1, 3), (5, 0), (6, 1) },
            conversion.Pools.Select(p => (p.PoolType, p.Count)));
        Assert.Equal(4, conversion.Records.Count);
        Assert.All(conversion.Records, r => Assert.Equal("100000001", r.PlayerId));
    }

    [Fact]
    public void 记录ID与从接口拉取时相同()
    {
        var fromApi = GachaRecordIds.Assign("100000001", 1, GachaApiParser.Parse(GachaSamples.SuccessJson).Items);

        var converted = LegacyPoolFile.Convert("100000001", Sample, Catalog).Records.Where(r => r.PoolType == 1);

        Assert.Equal(fromApi, converted);
    }

    [Fact]
    public void 时间按服务器时区()
    {
        var record = LegacyPoolFile.Convert("100000001", Sample, Catalog).Records.Single(r => r.PoolType == 6);

        Assert.Equal(TimeSpan.FromHours(8), record.Time.Offset);
        Assert.Equal(22, record.Time.Hour);
    }

    [Fact]
    public void 不认识的卡池名称_报错()
    {
        var e = Assert.Throws<LegacyFormatException>(() =>
            LegacyPoolFile.Convert("100000001", """{"角色活動喚取":[]}""", Catalog));

        Assert.Contains("角色活動喚取", e.Message);
    }

    [Fact]
    public void 记录不是从新到旧_报错()
    {
        var json = """
            {"角色活动唤取":[
              {"resourceId":1,"qualityLevel":3,"resourceType":"武器","name":"a","count":1,"time":"2026-11-12 11:16:22"},
              {"resourceId":2,"qualityLevel":3,"resourceType":"武器","name":"b","count":1,"time":"2026-11-12 11:16:30"}
            ]}
            """;

        var e = Assert.Throws<LegacyFormatException>(() => LegacyPoolFile.Convert("100000001", json, Catalog));

        Assert.Contains("第 2 条", e.Message);
    }

    [Fact]
    public void 记录缺字段_指出卡池和第几条()
    {
        var json = """
            {"武器活动唤取":[
              {"resourceId":1,"qualityLevel":3,"resourceType":"武器","name":"a","count":1,"time":"2026-11-12 11:16:30"},
              {"resourceId":2,"qualityLevel":3,"resourceType":"武器","count":1,"time":"2026-11-12 11:16:22"}
            ]}
            """;

        var e = Assert.Throws<LegacyFormatException>(() => LegacyPoolFile.Convert("100000001", json, Catalog));

        Assert.Contains("「武器活动唤取」第 2 条", e.Message);
    }

    [Fact]
    public void 不是JSON_报错()
    {
        Assert.Throws<LegacyFormatException>(() => LegacyPoolFile.Convert("100000001", "不是 JSON", Catalog));
    }
}