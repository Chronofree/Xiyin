using System.Text;
using System.Text.Json;
using Xiyin.Core.Game;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Resource;

// 退出时暂停着的任务：下次启动后台时恢复成“已暂停”，进度只用于显示
public sealed record PausedTask(
    ResourceOperation Operation,
    string TargetVersion,
    ResourceStage Stage,
    long DoneBytes,
    long TotalBytes)
{
    // 目标版本要比本地新；预下载还要临时目录还在、没有下载完
    public bool IsCurrent(GameInstallInfo? info)
    {
        if (info is null
            || InstalledPacks.LowestOf(info.Bundles) is not { } local
            || !ResourceUpdatePlanner.IsNewer(TargetVersion, local))
        {
            return false;
        }

        return Operation switch
        {
            ResourceOperation.Update => true,
            ResourceOperation.Predownload =>
                Directory.Exists(DownloadDirectory.ForVersion(info.Directory, TargetVersion))
                && !ResourceStaging.Read(info.Directory, local, TargetVersion).Predownloaded,
            _ => false,
        };
    }
}

// 存在设置里，只记预下载和更新
public sealed class PausedTaskStore(ISettingStore settings)
{
    // 暂停着的预下载或更新记下来，其他情况清除
    public void Save(ResourceProgress? progress)
    {
        if (progress is not
            {
                Status: ResourceTaskStatus.Paused,
                Operation: ResourceOperation.Predownload or ResourceOperation.Update,
                TargetVersion: { Length: > 0 } target,
            })
        {
            settings.Set(SettingKeys.ResourcePaused, "");
            return;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("operation", progress.Operation.ToString());
            writer.WriteString("target", target);
            writer.WriteString("stage", progress.Stage.ToString());
            writer.WriteNumber("done", progress.Transfer.DoneBytes);
            writer.WriteNumber("total", progress.Transfer.TotalBytes);
            writer.WriteEndObject();
        }

        settings.Set(SettingKeys.ResourcePaused, Encoding.UTF8.GetString(stream.ToArray()));
    }

    // 读出后清除，只恢复一次
    public PausedTask? Take()
    {
        var json = settings.Get(SettingKeys.ResourcePaused);
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        settings.Set(SettingKeys.ResourcePaused, "");
        return Parse(json);
    }

    private static PausedTask? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && Enum.TryParse<ResourceOperation>(StringOf(root, "operation"), out var operation)
                && StringOf(root, "target") is { Length: > 0 } target
                && Enum.TryParse<ResourceStage>(StringOf(root, "stage"), out var stage)
                && root.TryGetProperty("done", out var done) && done.TryGetInt64(out var doneBytes)
                && root.TryGetProperty("total", out var total) && total.TryGetInt64(out var totalBytes))
            {
                return new PausedTask(operation, target, stage, doneBytes, totalBytes);
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    private static string? StringOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
