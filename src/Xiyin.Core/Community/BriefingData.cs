using System.Text.Json;
using Xiyin.Core.Common;

namespace Xiyin.Core.Community;

public enum BriefingKind
{
    Week,

    Month,

    Version,
}

public static class BriefingKinds
{
    public static readonly IReadOnlyList<BriefingKind> All = new[] { BriefingKind.Week, BriefingKind.Month, BriefingKind.Version };

    // 存进数据库的名字，也是接口地址的最后一段
    public static string Key(BriefingKind kind) => kind switch
    {
        BriefingKind.Week => "week",
        BriefingKind.Month => "month",
        _ => "version",
    };

    public static string Name(BriefingKind kind) => kind switch
    {
        BriefingKind.Week => "周",
        BriefingKind.Month => "月",
        _ => "版本",
    };
}

// 资源编号：1 贝币、2 星声、3 唤声涡纹、4 浮金波纹和铸潮波纹（合在一起统计）
public sealed record BriefingResourceInfo(int Type, string Name, string IconUrl);

public static class BriefingResources
{
    // 显示顺序
    public static readonly IReadOnlyList<BriefingResourceInfo> All = new[]
    {
        new BriefingResourceInfo(2, "星声", "https://web-static.kurobbs.com/adminConfig/68/goods_icon/1724125228687.png"),
        new BriefingResourceInfo(4, "浮金波纹 · 铸潮波纹", "https://web-static.kurobbs.com/resource-briefing/assets/ico-radiant-cf3e42a8.png"),
        new BriefingResourceInfo(3, "唤声涡纹", "https://web-static.kurobbs.com/resource-briefing/assets/ico-lustrous-4a2c2ff8.png"),
        new BriefingResourceInfo(1, "贝币", "https://web-static.kurobbs.com/resource-briefing/assets/ico-coin-33fc60e0.png"),
    };

    public static BriefingResourceInfo? Find(int type) => All.FirstOrDefault(r => r.Type == type);
}

// Index：周 202647、月 202611、版本 30800
public sealed record BriefingPeriod(BriefingKind Kind, int Index, string Title);

public sealed record BriefingSource(string Name, long Count);

// Increase：官方给的比上期，如“11%”；进行中的一期为空，已结束的也可能为空
public sealed record BriefingResource(int Type, long Total, string Increase, IReadOnlyList<BriefingSource> Sources);

public sealed record BriefingData(IReadOnlyList<BriefingResource> Resources);

public static class BriefingParser
{
    // 每种从新到旧；JSON 不对时返回 null
    public static IReadOnlyDictionary<BriefingKind, IReadOnlyList<BriefingPeriod>>? ReadPeriods(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var result = new Dictionary<BriefingKind, IReadOnlyList<BriefingPeriod>>();
            foreach (var kind in BriefingKinds.All)
            {
                var name = BriefingKinds.Key(kind) + "s";
                var list = new List<BriefingPeriod>();
                foreach (var item in root.ReadObjects(name))
                {
                    if (item.ReadLongOrText("index") is { } index && index > 0 && index <= int.MaxValue)
                    {
                        list.Add(new BriefingPeriod(kind, (int)index, item.ReadString("title") ?? ""));
                    }
                }

                result[kind] = list.OrderByDescending(p => p.Index).ToList();
            }

            return result;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    public static BriefingData? Read(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var resources = root.ReadObjects("itemList")
                .Where(i => i.ReadLongOrText("type") is not null)
                .Select(i => new BriefingResource(
                    (int)i.ReadLongOrText("type")!.Value,
                    i.ReadLongOrText("total") ?? 0,
                    i.ReadString("inc") ?? "",
                    Sources(i, "detail")))
                .ToList();

            // 没有 itemList 时退回旧字段，只有贝币和星声
            if (resources.Count == 0)
            {
                if (root.ReadLongOrText("totalCoin") is { } coin)
                {
                    resources.Add(new BriefingResource(1, coin, root.ReadString("coinInc") ?? "", Sources(root, "coinList")));
                }

                if (root.ReadLongOrText("totalStar") is { } star)
                {
                    resources.Add(new BriefingResource(2, star, root.ReadString("starInc") ?? "", Sources(root, "starList")));
                }
            }

            return resources.Count > 0 ? new BriefingData(resources) : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static IReadOnlyList<BriefingSource> Sources(JsonElement element, string name) =>
        element.ReadObjects(name)
            .OrderBy(s => s.ReadLongOrText("sort") ?? 0)
            .Select(s => new BriefingSource(s.ReadString("type") ?? "", s.ReadLongOrText("num") ?? 0))
            .ToList();
}
