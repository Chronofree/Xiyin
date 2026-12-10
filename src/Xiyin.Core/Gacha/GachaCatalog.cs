using System.Reflection;
using System.Text.Json;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Gacha;

// 卡池类型的规则；Beginner 表示新手卡池
public sealed record GachaPool(int Type, string Name, int FiveStarPity, int FourStarPity, bool FiftyFifty, bool Beginner = false)
{
    public static GachaPool Unknown(int type) => new(type, $"卡池 {type}", 80, 10, false);
}

// 卡池名称、保底数、常驻五星名单
public sealed class GachaCatalog(IReadOnlyList<GachaPool> pools, IReadOnlySet<string> standardFiveStars)
{
    public IReadOnlyList<GachaPool> Pools { get; } = pools;

    public IReadOnlySet<string> StandardFiveStars { get; } = standardFiveStars;

    public GachaPool Find(int type) => Pools.FirstOrDefault(p => p.Type == type) ?? GachaPool.Unknown(type);
}

public static class GachaCatalogParser
{
    public static GachaCatalog? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json.TrimStart('\uFEFF'));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("pools", out var poolsElement)
                || poolsElement.ValueKind != JsonValueKind.Array
                || !root.TryGetProperty("standardFiveStars", out var standardElement)
                || standardElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var pools = new List<GachaPool>();
            foreach (var element in poolsElement.EnumerateArray())
            {
                if (ParsePool(element) is not { } pool || pools.Any(p => p.Type == pool.Type))
                {
                    return null;
                }

                pools.Add(pool);
            }

            var standard = new HashSet<string>(StringComparer.Ordinal);
            foreach (var element in standardElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(element.GetString()))
                {
                    return null;
                }

                standard.Add(element.GetString()!.Trim());
            }

            return pools.Count == 0 ? null : new GachaCatalog(pools.OrderBy(p => p.Type).ToList(), standard);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static GachaPool? ParsePool(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object
            || ReadInt(element, "type") is not { } type
            || ReadInt(element, "fiveStarPity") is not { } fiveStarPity
            || ReadInt(element, "fourStarPity") is not { } fourStarPity
            || !element.TryGetProperty("name", out var nameElement)
            || nameElement.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(nameElement.GetString())
            || ReadBool(element, "fiftyFifty") is not { } fiftyFifty
            || type is < 1 or > 99
            || fiveStarPity < 1
            || fourStarPity < 1)
        {
            return null;
        }

        var beginner = false;
        if (element.TryGetProperty("beginner", out _))
        {
            if (ReadBool(element, "beginner") is not { } value)
            {
                return null;
            }

            beginner = value;
        }

        return new GachaPool(type, nameElement.GetString()!.Trim(), fiveStarPity, fourStarPity, fiftyFifty, beginner);
    }

    private static int? ReadInt(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : null;

    private static bool? ReadBool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;
}

public interface IGachaCatalogProvider
{
    GachaCatalog Catalog { get; }

    bool OverrideInvalid { get; }
}

public sealed class GachaCatalogProvider : IGachaCatalogProvider
{
    public const string FileName = "pools.json";
    private const string ResourceName = "Xiyin.Core.Gacha.pools.json";

    public GachaCatalogProvider(DataPaths paths)
        : this(Path.Combine(paths.DataDirectory, FileName))
    {
    }

    public GachaCatalogProvider(string overridePath)
    {
        if (File.Exists(overridePath))
        {
            if (GachaCatalogParser.Parse(File.ReadAllText(overridePath)) is { } custom)
            {
                Catalog = custom;
                return;
            }

            OverrideInvalid = true;
        }

        Catalog = LoadBuiltIn();
    }

    public GachaCatalog Catalog { get; }

    public bool OverrideInvalid { get; }

    public static GachaCatalog LoadBuiltIn()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"找不到内置资源 {ResourceName}");
        using var reader = new StreamReader(stream);
        return GachaCatalogParser.Parse(reader.ReadToEnd())
            ?? throw new InvalidOperationException("内置 pools.json 格式不对");
    }
}