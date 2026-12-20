using System.Text.Json;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Gacha;

public interface IGachaSettings
{
    string? GetSelectedPlayer();

    void SetSelectedPlayer(string playerId);

    bool GetShowBeginnerPools();

    void SetShowBeginnerPools(bool show);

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

    public bool GetShowBeginnerPools() =>
        !bool.TryParse(settings.Get(SettingKeys.GachaShowBeginnerPools), out var show) || show;

    public void SetShowBeginnerPools(bool show) =>
        settings.Set(SettingKeys.GachaShowBeginnerPools, show.ToString());

    // 没单独设置过的卡池沿用旧版的全局开关，升级后统计结果不变
    public bool GetSkipFirstFiveStar(string playerId, int poolType) =>
        ReadPools().TryGetValue(PoolKey(playerId, poolType), out var skip) ? skip : LegacySkip();

    public void SetSkipFirstFiveStar(string playerId, int poolType, bool skip)
    {
        var pools = ReadPools();
        pools[PoolKey(playerId, poolType)] = skip;
        settings.Set(SettingKeys.GachaSkipFirstFiveStarPools, JsonSerializer.Serialize(pools));
    }

    private bool LegacySkip() =>
        bool.TryParse(settings.Get(SettingKeys.GachaSkipFirstFiveStar), out var skip) && skip;

    // 存成 {"UID:卡池类型": true/false}；内容坏了就当没设置过
    private Dictionary<string, bool> ReadPools()
    {
        if (settings.Get(SettingKeys.GachaSkipFirstFiveStarPools) is { Length: > 0 } json)
        {
            try
            {
                if (JsonSerializer.Deserialize<Dictionary<string, bool>>(json) is { } pools)
                {
                    return pools;
                }
            }
            catch (JsonException)
            {
                // 格式不对
            }
        }

        return [];
    }

    private static string PoolKey(string playerId, int poolType) => $"{playerId}:{poolType}";

    public static string? ChoosePlayer(IReadOnlyList<string> playerIds, string? saved) =>
        saved is not null && playerIds.Contains(saved) ? saved : playerIds.FirstOrDefault();
}