using System.Text.Json;

namespace Xiyin.Core.Resource;

// 从某个旧版本升级到这个资源包版本的补丁；MaxFileSize 是合成出的最大单个文件
public sealed record ResourcePatch(
    string FromVersion,
    string IndexFile,
    string? IndexFileMd5,
    string BaseUrl,
    long Size,
    long UncompressedSize,
    long? MaxFileSize);

public sealed record ResourcePack(
    string Name,
    string Version,
    string IndexFile,
    string? IndexFileMd5,
    string BaseUrl,
    long Size,
    long UncompressedSize,
    IReadOnlyList<ResourcePatch> Patches)
{
    public ResourcePatch? PatchFrom(string version) =>
        Patches.FirstOrDefault(p => string.Equals(p.FromVersion, version, StringComparison.OrdinalIgnoreCase));
}

// 一个版本的全部资源包，以及包体由哪些资源包组成
public sealed record ResourceRelease(
    IReadOnlyDictionary<string, ResourcePack> Packs,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Bundles)
{
    // 包体不存在或缺少资源包时返回 null
    public IReadOnlyList<ResourcePack>? PacksOf(string bundle)
    {
        if (!Bundles.TryGetValue(bundle, out var names) || names.Count == 0)
        {
            return null;
        }

        var packs = new List<ResourcePack>();
        foreach (var name in names)
        {
            if (!Packs.TryGetValue(name, out var pack))
            {
                return null;
            }

            packs.Add(pack);
        }

        return packs;
    }
}

// CheckWhitelist：校验时跳过的路径，以 / 结尾的表示整个目录
public sealed record LauncherIndex(
    IReadOnlyList<string> CdnUrls,
    ResourceRelease Current,
    ResourceRelease? Predownload,
    IReadOnlyList<string> KeyFiles,
    IReadOnlyList<string> CheckWhitelist);

public static class ResourceWhitelist
{
    public static bool IsSkipped(string dest, IReadOnlyList<string> whitelist) =>
        whitelist.Any(entry => entry.EndsWith('/')
            ? dest.StartsWith(entry, StringComparison.OrdinalIgnoreCase)
            : dest.Equals(entry, StringComparison.OrdinalIgnoreCase));
}

public static class LauncherIndexParser
{
    public static LauncherIndex? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || ParseRelease(root, null) is not { } current)
            {
                return null;
            }

            var predownload = root.TryGetProperty("predownload", out var pre) && pre.ValueKind == JsonValueKind.Object
                ? ParseRelease(pre, current.Bundles)
                : null;

            return new LauncherIndex(CdnUrlsOf(root), current, predownload, KeyFilesOf(root), WhitelistOf(root));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ResourceRelease? ParseRelease(
        JsonElement element,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? fallbackBundles)
    {
        var packs = new Dictionary<string, ResourcePack>(StringComparer.OrdinalIgnoreCase);
        if (element.TryGetProperty("resourcePacks", out var packList) && packList.ValueKind == JsonValueKind.Object)
        {
            foreach (var item in packList.EnumerateObject())
            {
                if (ParsePack(item.Name, item.Value) is { } pack)
                {
                    packs[pack.Name] = pack;
                }
            }
        }

        if (packs.Count == 0)
        {
            return null;
        }

        var bundles = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        if (element.TryGetProperty("bundles", out var bundleList) && bundleList.ValueKind == JsonValueKind.Object)
        {
            foreach (var item in bundleList.EnumerateObject())
            {
                if (item.Value.ValueKind == JsonValueKind.Object
                    && item.Value.TryGetProperty("resourcePacks", out var names)
                    && names.ValueKind == JsonValueKind.Array)
                {
                    bundles[item.Name] = names.EnumerateArray()
                        .Where(n => n.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(n.GetString()))
                        .Select(n => n.GetString()!)
                        .ToList();
                }
            }
        }

        // 预下载没写包体时沿用当前的
        if (bundles.Count == 0 && fallbackBundles is not null)
        {
            return new ResourceRelease(packs, fallbackBundles);
        }

        return new ResourceRelease(packs, bundles);
    }

    private static ResourcePack? ParsePack(string name, JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object
            || StringOf(element, "version") is not { } version
            || StringOf(element, "indexFile") is not { } indexFile
            || StringOf(element, "baseUrl") is not { } baseUrl)
        {
            return null;
        }

        var patches = new List<ResourcePatch>();
        if (element.TryGetProperty("patchConfig", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (ParsePatch(item) is { } patch)
                {
                    patches.Add(patch);
                }
            }
        }

        return new ResourcePack(
            name,
            version,
            indexFile,
            StringOf(element, "indexFileMd5"),
            baseUrl,
            LongOf(element, "size") ?? 0,
            LongOf(element, "unCompressSize") ?? 0,
            patches);
    }

    private static ResourcePatch? ParsePatch(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object
            || StringOf(element, "version") is not { } version
            || StringOf(element, "indexFile") is not { } indexFile
            || StringOf(element, "baseUrl") is not { } baseUrl)
        {
            return null;
        }

        long? maxFile = element.TryGetProperty("ext", out var ext) && ext.ValueKind == JsonValueKind.Object
            ? LongOf(ext, "maxFileSize")
            : null;

        return new ResourcePatch(
            version,
            indexFile,
            StringOf(element, "indexFileMd5"),
            baseUrl,
            LongOf(element, "size") ?? 0,
            LongOf(element, "unCompressSize") ?? 0,
            maxFile);
    }

    // 只收 https 地址，统一以 / 结尾
    private static List<string> CdnUrlsOf(JsonElement root)
    {
        var urls = new List<string>();
        if (root.TryGetProperty("cdnList", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object
                    && StringOf(item, "url") is { } url
                    && Uri.TryCreate(url, UriKind.Absolute, out var uri)
                    && uri.Scheme == Uri.UriSchemeHttps)
                {
                    urls.Add(url.EndsWith('/') ? url : url + "/");
                }
            }
        }

        return urls;
    }

    private static List<string> KeyFilesOf(JsonElement root)
    {
        if (root.TryGetProperty("config", out var config)
            && config.ValueKind == JsonValueKind.Object
            && config.TryGetProperty("keyFileCheckList", out var list)
            && list.ValueKind == JsonValueKind.Array)
        {
            return list.EnumerateArray()
                .Where(f => f.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(f.GetString()))
                .Select(f => f.GetString()!)
                .ToList();
        }

        return [];
    }

    // config.experiment 里两处白名单，路径用冒号分隔
    private static List<string> WhitelistOf(JsonElement root)
    {
        var result = new List<string>();
        if (root.TryGetProperty("config", out var config)
            && config.ValueKind == JsonValueKind.Object
            && config.TryGetProperty("experiment", out var experiment)
            && experiment.ValueKind == JsonValueKind.Object)
        {
            foreach (var (section, key) in new[]
                     {
                         ("res_check", "fileCheckWhiteListConfig"),
                         ("repair", "repairFileCheckWhiteListConfig"),
                     })
            {
                if (experiment.TryGetProperty(section, out var part)
                    && part.ValueKind == JsonValueKind.Object
                    && StringOf(part, key) is { } text)
                {
                    result.AddRange(text.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                }
            }
        }

        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string? StringOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 } text
            ? text
            : null;

    private static long? LongOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt64(out var number)
            ? number
            : null;
}
