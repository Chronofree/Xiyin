using System.Globalization;
using System.Text.Json;
using Xiyin.Core.Gacha;

namespace Xiyin.Converter;

public sealed class LegacyFormatException(string message) : Exception(message);

public sealed record LegacyPoolCount(string PoolName, int PoolType, int Count);

public sealed record LegacyConversion(string PlayerId, IReadOnlyList<GachaRecord> Records, IReadOnlyList<LegacyPoolCount> Pools);

public static class LegacyPoolFile
{
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

    public static LegacyConversion Convert(string playerId, string json, GachaCatalog catalog)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json.TrimStart((char)0xFEFF));
        }
        catch (JsonException e)
        {
            throw new LegacyFormatException($"pool.json 不是有效的 JSON：{e.Message}");
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new LegacyFormatException("pool.json 的最外层不是对象");
            }

            var records = new List<GachaRecord>();
            var pools = new List<LegacyPoolCount>();

            foreach (var pool in document.RootElement.EnumerateObject())
            {
                var type = catalog.Pools.FirstOrDefault(p => p.Name == pool.Name)?.Type
                    ?? throw new LegacyFormatException($"不认识的卡池名称「{pool.Name}」");

                if (pools.Any(p => p.PoolType == type))
                {
                    throw new LegacyFormatException($"卡池「{pool.Name}」出现了两次");
                }

                if (pool.Value.ValueKind != JsonValueKind.Array)
                {
                    throw new LegacyFormatException($"「{pool.Name}」不是数组");
                }

                var items = new List<GachaApiItem>(pool.Value.GetArrayLength());
                var index = 0;
                foreach (var element in pool.Value.EnumerateArray())
                {
                    index++;
                    var item = ParseItem(element)
                        ?? throw new LegacyFormatException($"「{pool.Name}」第 {index} 条记录缺少字段或格式不对");

                    if (items.Count > 0 && item.Time > items[^1].Time)
                    {
                        throw new LegacyFormatException($"「{pool.Name}」第 {index} 条比前一条新，记录不是从新到旧排列");
                    }

                    items.Add(item);
                }

                records.AddRange(GachaRecordIds.Assign(playerId, type, items));
                pools.Add(new LegacyPoolCount(pool.Name, type, items.Count));
            }

            return new LegacyConversion(playerId, records, pools);
        }
    }

    private static GachaApiItem? ParseItem(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object
            || ReadText(element, "resourceId") is not { } itemId
            || ReadText(element, "name") is not { } name
            || ReadText(element, "resourceType") is not { } itemType
            || ReadInt(element, "qualityLevel") is not { } rank
            || ReadText(element, "time") is not { } timeText
            || !DateTime.TryParseExact(timeText, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return null;
        }

        var count = ReadInt(element, "count") ?? 1;
        return new GachaApiItem(itemId, name, itemType, rank, count, new DateTimeOffset(time, GachaRecordIds.ServerOffset));
    }

    private static string? ReadText(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        var text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };

        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static int? ReadInt(JsonElement element, string name) =>
        ReadText(element, name) is { } text && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
}