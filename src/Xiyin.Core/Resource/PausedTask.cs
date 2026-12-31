using System.Text;
using System.Text.Json;
using Xiyin.Core.Common;
using Xiyin.Core.Game;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Resource;

// 退出时暂停着的任务：下次启动后台时恢复成“已暂停”，进度只用于显示；ByGame：因游戏运行自动暂停
public sealed record PausedTask(
    ResourceOperation Operation,
    string? TargetVersion,
    ResourceStage Stage,
    long DoneBytes,
    long TotalBytes,
    bool ByGame = false)
{
    // 更新、预下载的目标版本要比本地新，校验修复的要和本地一样；除了更新，临时目录里都要有已下载的文件
    public bool IsCurrent(GameInstallInfo? info, StagedDownloads staged)
    {
        if (Operation == ResourceOperation.Install)
        {
            return staged.Find(Operation, null) is not null;
        }

        if (info is null || TargetVersion is not { } target || InstalledPacks.LowestOf(info.Bundles) is not { } local)
        {
            return false;
        }

        return Operation switch
        {
            ResourceOperation.Update => ResourceUpdatePlanner.IsNewer(target, local),
            ResourceOperation.Predownload =>
                ResourceUpdatePlanner.IsNewer(target, local)
                && Directory.Exists(DownloadDirectory.ForVersion(info.Directory, target))
                && !ResourceStaging.Read(info.Directory, local, target).Predownloaded,
            ResourceOperation.Repair =>
                string.Equals(target, local, StringComparison.OrdinalIgnoreCase)
                && staged.Find(Operation, target) is not null,
            _ => false,
        };
    }
}

// 存在设置里
public sealed class PausedTaskStore(ISettingStore settings)
{
    // 暂停着的任务记下来，其他情况清除
    public void Save(ResourceProgress? progress)
    {
        if (progress is not { Status: ResourceTaskStatus.Paused } || !HasTarget(progress.Operation, progress.TargetVersion))
        {
            settings.Set(SettingKeys.ResourcePaused, "");
            return;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("operation", progress.Operation.ToString());
            if (progress.TargetVersion is { } target)
            {
                writer.WriteString("target", target);
            }

            writer.WriteString("stage", progress.Stage.ToString());
            writer.WriteNumber("done", progress.Transfer.DoneBytes);
            writer.WriteNumber("total", progress.Transfer.TotalBytes);
            if (progress.PausedByGame)
            {
                writer.WriteBoolean("byGame", true);
            }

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

    // 只有安装没有目标版本
    private static bool HasTarget(ResourceOperation operation, string? target) =>
        operation == ResourceOperation.Install || !string.IsNullOrEmpty(target);

    private static PausedTask? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && Enum.TryParse<ResourceOperation>(root.ReadString("operation"), out var operation)
                && HasTarget(operation, root.ReadString("target"))
                && Enum.TryParse<ResourceStage>(root.ReadString("stage"), out var stage)
                && root.TryGetProperty("done", out var done) && done.TryGetInt64(out var doneBytes)
                && root.TryGetProperty("total", out var total) && total.TryGetInt64(out var totalBytes))
            {
                // 旧版的记录没有这一项，当作用户暂停
                var byGame = root.TryGetProperty("byGame", out var value) && value.ValueKind == JsonValueKind.True;
                return new PausedTask(operation, root.ReadString("target"), stage, doneBytes, totalBytes, byGame);
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }
}
