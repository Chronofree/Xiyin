using System.Text.Json;

namespace Xiyin.Core.Game;

public sealed record ResourceBundle(string Name, string LaunchValue, string? Version = null)
{
    public string DisplayName => Name.ToUpperInvariant() switch
    {
        "UHD" => "极致",
        "HD" => "高清",
        "SD" => "流畅",
        _ => Name,
    };
}

public interface IResourceBundleReader
{
    IReadOnlyList<ResourceBundle> Read(string gameDirectory);
}

public sealed class ResourceBundleReader : IResourceBundleReader
{
    public IReadOnlyList<ResourceBundle> Read(string gameDirectory) => ResourceBundles.ReadFromGame(gameDirectory);
}

public static class ResourceBundles
{
    public const string ConfigFileName = "launcherDownloadConfig.json";

    // 清晰度从高到低：极致、高清、流畅
    private static readonly string[] QualityOrder = ["UHD", "HD", "SD"];

    public static IReadOnlyList<ResourceBundle> Parse(string json)
    {
        var result = new List<ResourceBundle>();
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("bundles", out var bundles)
                || bundles.ValueKind != JsonValueKind.Object)
            {
                return result;
            }

            foreach (var bundle in bundles.EnumerateObject())
            {
                result.Add(new ResourceBundle(bundle.Name, LaunchValueOf(bundle), VersionOf(bundle)));
            }
        }
        catch (JsonException)
        {
            // 文件内容不是合法的 JSON
        }

        return result;
    }

    public static IReadOnlyList<ResourceBundle> ReadFromGame(string gameDirectory)
    {
        var path = Path.Combine(gameDirectory, ConfigFileName);
        return File.Exists(path) ? Parse(File.ReadAllText(path)) : [];
    }

    public static ResourceBundle? ChooseDefault(IReadOnlyList<ResourceBundle> installed, string? preferredName)
    {
        var preferred = installed.FirstOrDefault(
            b => b.Name.Equals(preferredName, StringComparison.OrdinalIgnoreCase));
        if (preferred is not null)
        {
            return preferred;
        }

        return installed.OrderBy(Rank).FirstOrDefault();
    }

    private static int Rank(ResourceBundle bundle)
    {
        var index = Array.FindIndex(QualityOrder, q => q.Equals(bundle.Name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 ? index : QualityOrder.Length;
    }

    private static string? VersionOf(JsonProperty bundle) =>
        bundle.Value.ValueKind == JsonValueKind.Object
        && bundle.Value.TryGetProperty("version", out var version)
        && version.ValueKind == JsonValueKind.String
        && version.GetString() is { Length: > 0 } text
            ? text
            : null;

    private static string LaunchValueOf(JsonProperty bundle)
    {
        if (bundle.Value.ValueKind == JsonValueKind.Object
            && bundle.Value.TryGetProperty("resourcePacks", out var packs)
            && packs.ValueKind == JsonValueKind.Array)
        {
            foreach (var pack in packs.EnumerateArray())
            {
                if (pack.ValueKind == JsonValueKind.String
                    && pack.GetString() is { } value
                    && !value.Equals("common", StringComparison.OrdinalIgnoreCase))
                {
                    return value;
                }
            }
        }

        return bundle.Name.ToLowerInvariant();
    }
}