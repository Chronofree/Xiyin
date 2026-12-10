using Xiyin.Core.Storage;

namespace Xiyin.Core.Home;

public interface IHomeSettings
{
    bool GetShowInfoCard();

    void SetShowInfoCard(bool show);
}

public sealed class HomeSettings(ISettingStore settings) : IHomeSettings
{
    public bool GetShowInfoCard() =>
        !bool.TryParse(settings.Get(SettingKeys.HomeShowInfoCard), out var show) || show;

    public void SetShowInfoCard(bool show) =>
        settings.Set(SettingKeys.HomeShowInfoCard, show.ToString());
}