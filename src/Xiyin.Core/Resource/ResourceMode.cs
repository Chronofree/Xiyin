using Xiyin.Core.Storage;

namespace Xiyin.Core.Resource;

// 下载模式：精简跳过进入游戏后才需要的资源，游戏会按账号进度自己下载
public enum ResourceMode
{
    Full,
    Minimal,
}

public interface IResourceModeRequests
{
    // 界面开始预下载或更新前写入
    void Set(string targetVersion, ResourceMode mode);

    // 任务开始时读出并清除；目标版本对不上时返回 null
    ResourceMode? Take(string targetVersion);

    // 最近一次预下载或更新用的模式，版本内的小更新沿用；没有记录时为 null
    ResourceMode? Last { get; }

    void Remember(ResourceMode mode);
}

// 存在设置里，格式是“目标版本|模式”
public sealed class ResourceModeRequests(ISettingStore settings) : IResourceModeRequests
{
    public void Set(string targetVersion, ResourceMode mode) =>
        settings.Set(SettingKeys.ResourceModeRequest, $"{targetVersion}|{mode}");

    public ResourceMode? Last => Parse(settings.Get(SettingKeys.ResourceLastMode));

    public void Remember(ResourceMode mode) => settings.Set(SettingKeys.ResourceLastMode, mode.ToString());

    private static ResourceMode? Parse(string? text) =>
        Enum.TryParse<ResourceMode>(text, out var mode) && Enum.IsDefined(mode) ? mode : null;

    public ResourceMode? Take(string targetVersion)
    {
        var value = settings.Get(SettingKeys.ResourceModeRequest);
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        settings.Set(SettingKeys.ResourceModeRequest, "");
        var parts = value.Split('|');
        return parts.Length == 2
            && string.Equals(parts[0], targetVersion, StringComparison.OrdinalIgnoreCase)
                ? Parse(parts[1])
                : null;
    }
}
