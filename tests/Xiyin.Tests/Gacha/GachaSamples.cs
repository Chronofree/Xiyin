using System.Globalization;
using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public static class GachaSamples
{
    public static readonly GachaLink Link = GachaLinkParser.Parse(GameLogSamples.Link())!;

    public static GachaApiItem Item(string time, string name = "源能臂铠·测肆", string itemId = "21040023", string itemType = "武器", int rank = 3) =>
        new(itemId, name, itemType, rank, 1,
            new DateTimeOffset(DateTime.ParseExact(time, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), GachaRecordIds.ServerOffset));

    // 一次十连：10 条同一秒，从新到旧
    public static IReadOnlyList<GachaApiItem> TenPull(string time) =>
        Enumerable.Range(1, 10).Select(i => Item(time, $"物品{i:D2}", itemId: $"9{i:D2}")).Reverse().ToList();

    public const string SuccessJson = """
        {"code":0,"message":"success","data":[
        {"cardPoolType":"角色精准调谐","resourceId":1512,"qualityLevel":5,"resourceType":"角色","name":"莉莉","count":1,"time":"2026-11-12 11:16:30"},
        {"cardPoolType":"角色精准调谐","resourceId":21040023,"qualityLevel":3,"resourceType":"武器","name":"源能臂铠·测肆","count":1,"time":"2026-11-12 11:16:30"},
        {"cardPoolType":"10","resourceId":21010043,"qualityLevel":3,"resourceType":"武器","name":"远行者长刃·辟路","count":1,"time":"2026-11-12 11:16:22"}
        ]}
        """;
}