using Xiyin.Core.Storage;

namespace Xiyin.Core.Gacha;

public interface IGachaSettings
{
    string? GetSelectedPlayer();

    void SetSelectedPlayer(string playerId);

    bool GetShowBeginnerPools();

    void SetShowBeginnerPools(bool show);

    bool GetSkipFirstFiveStar();

    void SetSkipFirstFiveStar(bool skip);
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

    public bool GetSkipFirstFiveStar() =>
        bool.TryParse(settings.Get(SettingKeys.GachaSkipFirstFiveStar), out var skip) && skip;

    public void SetSkipFirstFiveStar(bool skip) =>
        settings.Set(SettingKeys.GachaSkipFirstFiveStar, skip.ToString());

    public static string? ChoosePlayer(IReadOnlyList<string> playerIds, string? saved) =>
        saved is not null && playerIds.Contains(saved) ? saved : playerIds.FirstOrDefault();
}