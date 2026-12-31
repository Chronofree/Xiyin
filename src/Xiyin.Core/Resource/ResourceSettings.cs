using System.Globalization;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Resource;

public interface IResourceSettings
{
    // 每秒字节数；null 表示不限速
    long? GetSpeedLimit();

    void SetSpeedLimit(long? bytesPerSecond);

    event Action<long?>? SpeedLimitChanged;

    // 游戏运行时自动暂停预下载，默认打开；后台进程在游戏启动时读取
    bool PausePredownloadInGame { get; set; }
}

public sealed class ResourceSettings(ISettingStore settings) : IResourceSettings
{
    public event Action<long?>? SpeedLimitChanged;

    public bool PausePredownloadInGame
    {
        get => settings.Get(SettingKeys.ResourcePausePredownloadInGame) != "0";
        set => settings.Set(SettingKeys.ResourcePausePredownloadInGame, value ? "1" : "0");
    }

    public long? GetSpeedLimit() =>
        long.TryParse(settings.Get(SettingKeys.ResourceSpeedLimit), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
        && value > 0
            ? value
            : null;

    public void SetSpeedLimit(long? bytesPerSecond)
    {
        var value = bytesPerSecond is > 0 ? bytesPerSecond : null;
        settings.Set(SettingKeys.ResourceSpeedLimit, value?.ToString(CultureInfo.InvariantCulture) ?? "");
        SpeedLimitChanged?.Invoke(value);
    }
}
