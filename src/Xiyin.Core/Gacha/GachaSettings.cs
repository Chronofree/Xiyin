using System.Text;
using System.Text.Json;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Gacha;

public interface IGachaSettings
{
    string? GetSelectedPlayer();

    void SetSelectedPlayer(string playerId);

    // 总览左栏的新手卡池是否展开，默认收起
    bool GetBeginnerExpanded();

    void SetBeginnerExpanded(bool expanded);

    // 复制链接时不再显示说明
    bool GetSkipCopyLinkWarning();

    void SetSkipCopyLinkWarning(bool skip);

    // 每个 UID 的每个卡池分别设置
    bool GetSkipFirstFiveStar(string playerId, int poolType);

    void SetSkipFirstFiveStar(string playerId, int poolType, bool skip);
}

public sealed class GachaSettings(ISettingStore settings) : IGachaSettings
{
    public string? GetSelectedPlayer() =>
        settings.Get(SettingKeys.GachaSelectedPlayer) is { Length: > 0 } id ? id : null;

    public void SetSelectedPlayer(string playerId) =>
        settings.Set(SettingKeys.GachaSelectedPlayer, playerId);

    public bool GetBeginnerExpanded() =>
        bool.TryParse(settings.Get(SettingKeys.GachaBeginnerExpanded), out var expanded) && expanded;

    public void SetBeginnerExpanded(bool expanded) =>
        settings.Set(SettingKeys.GachaBeginnerExpanded, expanded.ToString());

    public bool GetSkipCopyLinkWarning() =>
        bool.TryParse(settings.Get(SettingKeys.GachaSkipCopyLinkWarning), out var skip) && skip;

    public void SetSkipCopyLinkWarning(bool skip) =>
        settings.Set(SettingKeys.GachaSkipCopyLinkWarning, skip.ToString());

    // 没单独设置过的卡池沿用旧版的全局开关，升级后统计结果不变
    public bool GetSkipFirstFiveStar(string playerId, int poolType) =>
        ReadPools().TryGetValue(PoolKey(playerId, poolType), out var skip) ? skip : LegacySkip();

    public void SetSkipFirstFiveStar(string playerId, int poolType, bool skip)
    {
        var pools = ReadPools();
        pools[PoolKey(playerId, poolType)] = skip;
        settings.Set(SettingKeys.GachaSkipFirstFiveStarPools, WritePools(pools));
    }

    private bool LegacySkip() =>
        bool.TryParse(settings.Get(SettingKeys.GachaSkipFirstFiveStar), out var skip) && skip;

    // 存成 {"UID:卡池类型": true/false}；内容坏了就当没设置过
    // 手动读写，不用 JsonSerializer：发布版裁剪后不能用反射
    private Dictionary<string, bool> ReadPools()
    {
        var pools = new Dictionary<string, bool>();
        if (settings.Get(SettingKeys.GachaSkipFirstFiveStarPools) is not { Length: > 0 } json)
        {
            return pools;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return pools;
            }

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    pools[property.Name] = property.Value.GetBoolean();
                }
            }
        }
        catch (JsonException)
        {
            pools.Clear(); // 格式不对
        }

        return pools;
    }

    private static string WritePools(Dictionary<string, bool> pools)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var (key, skip) in pools)
            {
                writer.WriteBoolean(key, skip);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string PoolKey(string playerId, int poolType) => $"{playerId}:{poolType}";

    public static string? ChoosePlayer(IReadOnlyList<string> playerIds, string? saved) =>
        saved is not null && playerIds.Contains(saved) ? saved : playerIds.FirstOrDefault();
}