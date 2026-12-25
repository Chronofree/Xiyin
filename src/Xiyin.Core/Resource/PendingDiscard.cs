using System.Text;
using System.Text.Json;
using Xiyin.Core.Common;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Resource;

// 用户取消任务后等着删除的临时文件；Bytes 是已下载的大小，不知道时为 0
public sealed record PendingDiscard(
    ResourceOperation Operation,
    string? TargetVersion,
    string Folder,
    long Bytes,
    DateTimeOffset DueAt)
{
    // 系统时间往回调过时也算到时间
    public bool IsDue(DateTimeOffset now) => now >= DueAt || DueAt - now > DownloadDiscarder.Delay;
}

// 存在设置里：后台进程写，界面进程读
public sealed class PendingDiscardStore(ISettingStore settings)
{
    public PendingDiscard? Get() => Parse(settings.Get(SettingKeys.ResourceDiscard));

    public void Set(PendingDiscard pending)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("operation", pending.Operation.ToString());
            if (pending.TargetVersion is { } target)
            {
                writer.WriteString("target", target);
            }

            writer.WriteString("folder", pending.Folder);
            writer.WriteNumber("bytes", pending.Bytes);
            writer.WriteString("due", pending.DueAt);
            writer.WriteEndObject();
        }

        settings.Set(SettingKeys.ResourceDiscard, Encoding.UTF8.GetString(stream.ToArray()));
    }

    public void Clear() => settings.Set(SettingKeys.ResourceDiscard, "");

    private static PendingDiscard? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && Enum.TryParse<ResourceOperation>(root.ReadString("operation"), out var operation)
                && root.ReadString("folder") is { Length: > 0 } folder
                && root.TryGetProperty("bytes", out var size)
                && size.ValueKind == JsonValueKind.Number
                && size.TryGetInt64(out var bytes)
                && root.TryGetProperty("due", out var due)
                && due.ValueKind == JsonValueKind.String
                && due.TryGetDateTimeOffset(out var dueAt))
            {
                return new PendingDiscard(operation, root.ReadString("target"), folder, bytes, dueAt);
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }
}
