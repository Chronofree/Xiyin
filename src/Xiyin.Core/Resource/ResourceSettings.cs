using System.Globalization;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Resource;

public interface IResourceSettings
{
    // 每秒字节数；null 表示不限速
    long? GetSpeedLimit();

    void SetSpeedLimit(long? bytesPerSecond);

    event Action<long?>? SpeedLimitChanged;
}

public sealed class ResourceSettings(ISettingStore settings) : IResourceSettings
{
    public event Action<long?>? SpeedLimitChanged;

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
