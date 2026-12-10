using System.Text;
using System.Text.Json;

namespace Xiyin.Core.Resource;

public enum ResourceCommandKind
{
    Start,
    Pause,
    Resume,
    Cancel,

    // 限速等设置改了，后台重新读取
    Settings,
}

// 界面进程发给后台进程的指令；Id 不为 0 的需要回复
public sealed record ResourceCommand(
    ResourceCommandKind Kind,
    int Id = 0,
    ResourceOperation Operation = ResourceOperation.Repair,
    string? TargetVersion = null);

// 后台进程发给界面进程的消息：当前任务（没有任务时为 null），或对某条指令的回复
public abstract record ResourceServerMessage;

public sealed record ResourceProgressMessage(ResourceProgress? Progress) : ResourceServerMessage;

public sealed record ResourceReplyMessage(int Id, bool Ok) : ResourceServerMessage;

// 每条消息一行 JSON
public static class ResourcePipeCodec
{
    public static string Write(ResourceCommand command) => Json(writer =>
    {
        writer.WriteString("type", Name(command.Kind));
        if (command.Id != 0)
        {
            writer.WriteNumber("id", command.Id);
        }

        if (command.Kind == ResourceCommandKind.Start)
        {
            writer.WriteString("operation", Name(command.Operation));
            if (command.TargetVersion is { } target)
            {
                writer.WriteString("target", target);
            }
        }
    });

    public static string Write(ResourceServerMessage message) => Json(writer =>
    {
        switch (message)
        {
            case ResourceReplyMessage reply:
                writer.WriteString("type", "reply");
                writer.WriteNumber("id", reply.Id);
                writer.WriteBoolean("ok", reply.Ok);
                break;

            case ResourceProgressMessage { Progress: var progress }:
                writer.WriteString("type", "progress");
                if (progress is null)
                {
                    writer.WriteNull("task");
                    break;
                }

                writer.WriteStartObject("task");
                writer.WriteString("operation", Name(progress.Operation));
                if (progress.TargetVersion is { } target)
                {
                    writer.WriteString("target", target);
                }

                writer.WriteString("status", Name(progress.Status));
                writer.WriteString("stage", Name(progress.Stage));
                writer.WriteNumber("done", progress.Transfer.DoneBytes);
                writer.WriteNumber("total", progress.Transfer.TotalBytes);
                if (progress.Transfer.BytesPerSecond is { } speed)
                {
                    writer.WriteNumber("speed", speed);
                }

                if (progress.Transfer.Remaining is { } remaining)
                {
                    writer.WriteNumber("remaining", remaining.TotalSeconds);
                }

                if (progress.Error != ResourceError.None)
                {
                    writer.WriteString("error", Name(progress.Error));
                }

                if (progress.ErrorDetail is { } detail)
                {
                    writer.WriteString("detail", detail);
                }

                if (progress.AffectedFiles is { } affected)
                {
                    writer.WriteNumber("affected", affected);
                }

                writer.WriteEndObject();
                break;
        }
    });

    public static ResourceCommand? ParseCommand(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (!TryEnum<ResourceCommandKind>(root, "type", out var kind))
            {
                return null;
            }

            var id = root.TryGetProperty("id", out var idValue) && idValue.TryGetInt32(out var number) ? number : 0;
            if (kind != ResourceCommandKind.Start)
            {
                return new ResourceCommand(kind, id);
            }

            return TryEnum<ResourceOperation>(root, "operation", out var operation)
                ? new ResourceCommand(kind, id, operation, StringOf(root, "target"))
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static ResourceServerMessage? ParseServerMessage(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            switch (StringOf(root, "type"))
            {
                case "reply":
                    return root.TryGetProperty("id", out var id) && id.TryGetInt32(out var number)
                        && root.TryGetProperty("ok", out var ok) && ok.ValueKind is JsonValueKind.True or JsonValueKind.False
                            ? new ResourceReplyMessage(number, ok.GetBoolean())
                            : null;

                case "progress":
                    if (!root.TryGetProperty("task", out var task) || task.ValueKind == JsonValueKind.Null)
                    {
                        return new ResourceProgressMessage(null);
                    }

                    return ParseProgress(task) is { } progress ? new ResourceProgressMessage(progress) : null;

                default:
                    return null;
            }
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ResourceProgress? ParseProgress(JsonElement task)
    {
        if (task.ValueKind != JsonValueKind.Object
            || !TryEnum<ResourceOperation>(task, "operation", out var operation)
            || !TryEnum<ResourceTaskStatus>(task, "status", out var status)
            || !TryEnum<ResourceStage>(task, "stage", out var stage))
        {
            return null;
        }

        var error = TryEnum<ResourceError>(task, "error", out var value) ? value : ResourceError.None;
        var remaining = DoubleOf(task, "remaining") is { } seconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null;
        var transfer = new TransferSnapshot(
            (long)(DoubleOf(task, "done") ?? 0),
            (long)(DoubleOf(task, "total") ?? 0),
            DoubleOf(task, "speed"),
            remaining);
        var affected = DoubleOf(task, "affected") is { } count ? (int)count : (int?)null;
        return new ResourceProgress(
            operation, StringOf(task, "target"), status, stage, transfer, error, StringOf(task, "detail"), affected);
    }

    // 枚举按名称写，首字母小写
    private static string Name<T>(T value)
        where T : struct, Enum
    {
        var name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static bool TryEnum<T>(JsonElement element, string name, out T value)
        where T : struct, Enum
    {
        value = default;
        return StringOf(element, name) is { Length: > 0 } text
            && char.IsLetter(text[0])
            && Enum.TryParse(text, ignoreCase: true, out value)
            && Enum.IsDefined(value);
    }

    private static string? StringOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static double? DoubleOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;

    private static string Json(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
