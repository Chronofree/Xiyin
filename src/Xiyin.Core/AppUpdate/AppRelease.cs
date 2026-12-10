using System.Text.Json;

namespace Xiyin.Core.AppUpdate;

// 发布附件；Sha256 为小写十六进制，取不到时为 null
public sealed record AppAsset(string Name, long Size, string Url, string? Sha256);

// 一个正式版本：版本号、更新说明、发布页面和更新包
public sealed record AppRelease(Version Version, string Tag, string Notes, string PageUrl, AppAsset? Package);

public static class AppVersions
{
    // 接受 v0.6.0、0.6.0、0.6.0-beta、0.6.0+abc；统一成三段
    public static Version? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var value = text.Trim().TrimStart('v', 'V');
        var end = value.IndexOfAny(['-', '+']);
        if (end >= 0)
        {
            value = value[..end];
        }

        if (!Version.TryParse(value, out var version))
        {
            return null;
        }

        return new Version(version.Major, version.Minor, Math.Max(version.Build, 0));
    }

    public static string Display(Version version) => $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}";
}

// 读取发布信息（最新正式版的 JSON）
public static class AppReleaseParser
{
    public const string PackagePrefix = "Xiyin-";
    public const string PackageSuffix = "-win-x64.zip";

    public static AppRelease? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || Bool(root, "draft")
                || Bool(root, "prerelease")
                || String(root, "tag_name") is not { } tag
                || AppVersions.Parse(tag) is not { } version)
            {
                return null;
            }

            var assets = new List<AppAsset>();
            if (root.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object
                        && String(item, "name") is { } name
                        && String(item, "browser_download_url") is { } url
                        && item.TryGetProperty("size", out var size)
                        && size.TryGetInt64(out var bytes))
                    {
                        assets.Add(new AppAsset(name, bytes, url, Sha256Of(String(item, "digest"))));
                    }
                }
            }

            return new AppRelease(version, tag, String(root, "body") ?? "", String(root, "html_url") ?? "", PickPackage(assets, version));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // 优先 Xiyin-v<版本>-win-x64.zip，其次任一 Xiyin-*-win-x64.zip
    public static AppAsset? PickPackage(IReadOnlyList<AppAsset> assets, Version version)
    {
        var exact = $"{PackagePrefix}v{AppVersions.Display(version)}{PackageSuffix}";
        return assets.FirstOrDefault(a => a.Name.Equals(exact, StringComparison.OrdinalIgnoreCase))
            ?? assets.FirstOrDefault(a => a.Name.StartsWith(PackagePrefix, StringComparison.OrdinalIgnoreCase)
                && a.Name.EndsWith(PackageSuffix, StringComparison.OrdinalIgnoreCase));
    }

    // "sha256:<十六进制>"
    private static string? Sha256Of(string? digest)
    {
        const string Prefix = "sha256:";
        if (digest is null || !digest.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var hex = digest[Prefix.Length..].Trim().ToLowerInvariant();
        return hex.Length == 64 && hex.All(Uri.IsHexDigit) ? hex : null;
    }

    private static string? String(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Bool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
