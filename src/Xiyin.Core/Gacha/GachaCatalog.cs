using System.Reflection;
using System.Text.Json;
using Xiyin.Core.Common;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Gacha;

// 卡池类型的规则；Beginner 表示新手卡池，ShortName 是名称太长时的简写
public sealed record GachaPool(
    int Type,
    string Name,
    int FiveStarPity,
    int FourStarPity,
    bool FiftyFifty,
    bool Beginner = false,
    string? ShortName = null)
{
    // 抽卡页显示的名称
    public string DisplayName => ShortName ?? Name;

    // 数据文件里没有的卡池类型为 false
    public bool IsKnown { get; init; } = true;

    // 这个卡池的五星是角色还是武器；看不出来时返回 null
    public string? FiveStarType =>
        !IsKnown ? null
        : Name.StartsWith(GachaIconIndex.WeaponType, StringComparison.Ordinal) ? GachaIconIndex.WeaponType
        : Beginner || Name.StartsWith(GachaIconIndex.CharacterType, StringComparison.Ordinal) ? GachaIconIndex.CharacterType
        : null;

    public static GachaPool Unknown(int type) => new(type, $"卡池 {type}", 80, 10, false) { IsKnown = false };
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
            || element.ReadInt("type") is not { } type
            || element.ReadInt("fiveStarPity") is not { } fiveStarPity
            || element.ReadInt("fourStarPity") is not { } fourStarPity
            || !element.TryGetProperty("name", out var nameElement)
            || nameElement.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(nameElement.GetString())
            || element.ReadBool("fiftyFifty") is not { } fiftyFifty
            || type is < 1 or > 99
            || fiveStarPity < 1
            || fourStarPity < 1)
        {
            return null;
        }

        var beginner = false;
        if (element.TryGetProperty("beginner", out _))
        {
            if (element.ReadBool("beginner") is not { } value)
            {
                return null;
            }

            beginner = value;
        }

        string? shortName = null;
        if (element.TryGetProperty("shortName", out _))
        {
            if (element.ReadString("shortName") is not { } text || string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            shortName = text.Trim();
        }

        return new GachaPool(
            type, nameElement.GetString()!.Trim(), fiveStarPity, fourStarPity, fiftyFifty, beginner, shortName);
    }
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
            ?? throw new InvalidOperationException("内置 pools.json 格式不正确");
    }
}