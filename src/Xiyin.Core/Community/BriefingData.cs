using System.Globalization;
using System.Text.Json;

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

// Increase：比上期，如“11%”；当前这一期为空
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
                foreach (var item in Items(root, name))
                {
                    if (Long(item, "index") is { } index && index > 0 && index <= int.MaxValue)
                    {
                        list.Add(new BriefingPeriod(kind, (int)index, Text(item, "title")));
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

            var resources = Items(root, "itemList")
                .Where(i => Long(i, "type") is not null)
                .Select(i => new BriefingResource(
                    (int)Long(i, "type")!.Value,
                    Long(i, "total") ?? 0,
                    Text(i, "inc"),
                    Sources(i, "detail")))
                .ToList();

            // 没有 itemList 时退回旧字段，只有贝币和星声
            if (resources.Count == 0)
            {
                if (Long(root, "totalCoin") is { } coin)
                {
                    resources.Add(new BriefingResource(1, coin, Text(root, "coinInc"), Sources(root, "coinList")));
                }

                if (Long(root, "totalStar") is { } star)
                {
                    resources.Add(new BriefingResource(2, star, Text(root, "starInc"), Sources(root, "starList")));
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
        Items(element, name)
            .OrderBy(s => Long(s, "sort") ?? 0)
            .Select(s => new BriefingSource(Text(s, "type"), Long(s, "num") ?? 0))
            .ToList();

    private static IEnumerable<JsonElement> Items(JsonElement element, string name) =>
        element.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).ToList()
            : Enumerable.Empty<JsonElement>();

    private static long? Long(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetInt64(out var number) => number,
            JsonValueKind.String when long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) => number,
            _ => null,
        };
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
}
