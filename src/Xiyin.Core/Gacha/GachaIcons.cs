using System.Globalization;
using System.Text;
using System.Text.Json;
using Xiyin.Core.Community;
using Xiyin.Core.Logging;

namespace Xiyin.Core.Gacha;

// Portrait：竖版半身图，显示时取上半部分；Square：方形图标；Avatar：官方头像，头发和饰品可以伸出圆外
public enum GachaIconShape
{
    Portrait,

    Square,

    Avatar,
}

public sealed record GachaIcon(string Url, GachaIconShape Shape);

// 图鉴里角色立绘、武器和头像的名称 → 图片地址
public sealed record GachaIconIndex(
    IReadOnlyDictionary<string, string> Characters,
    IReadOnlyDictionary<string, string> Weapons,
    IReadOnlyDictionary<string, string> Avatars,
    DateTimeOffset UpdatedAt)
{
    public const string CharacterType = "角色";
    public const string WeaponType = "武器";

    public static bool Supports(string itemType) => itemType is CharacterType or WeaponType;

    // 角色优先用头像，没有时用立绘
    public GachaIcon? Find(string name, string itemType) => itemType switch
    {
        CharacterType when Avatars.TryGetValue(name, out var url) => new GachaIcon(url, GachaIconShape.Avatar),
        CharacterType when Characters.TryGetValue(name, out var url) => new GachaIcon(url, GachaIconShape.Portrait),
        WeaponType when Weapons.TryGetValue(name, out var url) => new GachaIcon(url, GachaIconShape.Square),
        _ => null,
    };
}

public static class GachaIconParser
{
    // 图鉴目录的返回；格式不对或一条都没有返回 null，单条不完整的跳过
    public static IReadOnlyDictionary<string, string>? ParseCatalogue(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json.TrimStart('﻿'));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("code", out var code)
                || code.ValueKind != JsonValueKind.Number
                || code.GetInt32() != 200
                || !root.TryGetProperty("data", out var data)
                || data.ValueKind != JsonValueKind.Object
                || !data.TryGetProperty("results", out var results)
                || results.ValueKind != JsonValueKind.Object
                || !results.TryGetProperty("records", out var records)
                || records.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var record in records.EnumerateArray())
            {
                if (Text(record, "name") is { } name
                    && record.TryGetProperty("content", out var content)
                    && Text(content, "contentUrl") is { } url
                    && CommunityImageCache.IsSupported(url))
                {
                    map.TryAdd(name, url);
                }
            }

            return map.Count > 0 ? map : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    public static GachaIconIndex? ParseIndex(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json.TrimStart('﻿'));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || Text(root, "updatedAt") is not { } updated
                || !DateTimeOffset.TryParse(updated, CultureInfo.InvariantCulture, DateTimeStyles.None, out var updatedAt)
                || ReadMap(root, "characters") is not { } characters
                || ReadMap(root, "weapons") is not { } weapons)
            {
                return null;
            }

            // 旧版本存的索引没有头像
            var avatars = ReadMap(root, "avatars") ?? new Dictionary<string, string>();
            return new GachaIconIndex(characters, weapons, avatars, updatedAt);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string WriteIndex(GachaIconIndex index)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("updatedAt", index.UpdatedAt.ToString("O", CultureInfo.InvariantCulture));
            WriteMap(writer, "characters", index.Characters);
            WriteMap(writer, "weapons", index.Weapons);
            WriteMap(writer, "avatars", index.Avatars);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static Dictionary<string, string>? ReadMap(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.String && CommunityImageCache.IsSupported(property.Value.GetString()!))
            {
                map[property.Name] = property.Value.GetString()!;
            }
        }

        return map;
    }

    private static void WriteMap(Utf8JsonWriter writer, string name, IReadOnlyDictionary<string, string> map)
    {
        writer.WriteStartObject(name);
        foreach (var (key, value) in map)
        {
            writer.WriteString(key, value);
        }

        writer.WriteEndObject();
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
        && value.GetString()!.Trim() is { Length: > 0 } text
            ? text
            : null;
}

public interface IGachaIconSource
{
    // 找不到或下载失败返回 null
    Task<GachaIcon?> FindAsync(string name, string itemType);
}

// 索引存在本机；找不到某个名称、角色还没有头像或超过 7 天时，每次运行最多重新获取一次
public sealed class GachaIconSource(HttpClient http, string indexPath, TimeProvider time) : IGachaIconSource
{
    public const string CatalogueUrl = CommunityApi.BaseUrl + "/wiki/core/catalogue/item/getPage";
    public const int CharacterCatalogue = 1105;
    public const int WeaponCatalogue = 1106;
    public const int AvatarCatalogue = 1363;

    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _gate = new(1);
    private GachaIconIndex? _index;
    private bool _loaded;
    private bool _refreshed;

    public async Task<GachaIcon?> FindAsync(string name, string itemType)
    {
        if (!GachaIconIndex.Supports(itemType))
        {
            return null;
        }

        await _gate.WaitAsync();
        try
        {
            if (!_loaded)
            {
                _index = Load();
                _loaded = true;
            }

            var found = _index?.Find(name, itemType);
            var stale = _index is null || time.GetUtcNow() - _index.UpdatedAt > MaxAge;
            if ((found is null or { Shape: GachaIconShape.Portrait } || stale) && !_refreshed)
            {
                _refreshed = true;
                if (await DownloadAsync() is { } fresh)
                {
                    _index = fresh;
                    Save(fresh);
                    found = fresh.Find(name, itemType);
                }
            }

            return found;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<GachaIconIndex?> DownloadAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(RequestTimeout);
            var characters = await DownloadCatalogueAsync(CharacterCatalogue, timeout.Token);
            var weapons = await DownloadCatalogueAsync(WeaponCatalogue, timeout.Token);
            var avatars = await DownloadCatalogueAsync(AvatarCatalogue, timeout.Token);
            if (characters is null || weapons is null)
            {
                return null;
            }

            // 头像读不到时先用上次的
            return new GachaIconIndex(
                characters, weapons, avatars ?? _index?.Avatars ?? new Dictionary<string, string>(), time.GetUtcNow());
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Log.Warning("抽卡图标", "获取图鉴失败", e);
            return null;
        }
    }

    private async Task<IReadOnlyDictionary<string, string>?> DownloadCatalogueAsync(int catalogueId, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, CatalogueUrl)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["catalogueId"] = catalogueId.ToString(),
                ["page"] = "1",
                ["limit"] = "1000",
            }),
        };
        request.Headers.Add("wiki_type", "9");
        request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        using var response = await http.SendAsync(request, token);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        return GachaIconParser.ParseCatalogue(await response.Content.ReadAsStringAsync(token));
    }

    private GachaIconIndex? Load()
    {
        try
        {
            return File.Exists(indexPath) ? GachaIconParser.ParseIndex(File.ReadAllText(indexPath)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Save(GachaIconIndex index)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(indexPath)!);
            var temp = indexPath + ".tmp-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(temp, GachaIconParser.WriteIndex(index));
            File.Move(temp, indexPath, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning("抽卡图标", "保存索引失败", e);
        }
    }
}
