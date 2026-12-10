using System.Text;
using System.Text.Json;
using Xiyin.Core.Game;

namespace Xiyin.Core.Resource;

public enum ResourceCheckState
{
    UpToDate,
    UpdateAvailable,
    PredownloadAvailable,
    GameNotFound,
    BundleUnknown,
    Failed,
}

// 一个资源包要做的事：有补丁用补丁，没有就下载完整资源包；RequiredBytes 是合成时额外需要的空间
public sealed record PackPlan(
    string Pack,
    string FromVersion,
    string ToVersion,
    bool UsesPatch,
    long DownloadBytes,
    long RequiredBytes);

// Bundle：参与检查的包体，多个时用逗号分隔；LocalVersion：其中最低的版本
public sealed record ResourceCheckResult(
    ResourceCheckState State,
    DateTimeOffset CheckedAt,
    string? Bundle = null,
    string? LocalVersion = null,
    string? TargetVersion = null,
    IReadOnlyList<PackPlan>? Packs = null)
{
    public IReadOnlyList<PackPlan> PackPlans => Packs ?? [];

    public long DownloadBytes => PackPlans.Sum(p => p.DownloadBytes);

    // 下载的文件 + 合成时最大的一组（官方逐组合成，所以取最大值而不是相加）
    public long RequiredBytes => DownloadBytes + (PackPlans.Count == 0 ? 0 : PackPlans.Max(p => p.RequiredBytes));
}

public static class ResourceUpdatePlanner
{
    public static ResourceCheckResult Plan(LauncherIndex index, string bundle, string localVersion, DateTimeOffset now) =>
        Plan(index, [new ResourceBundle(bundle, bundle.ToLowerInvariant(), localVersion)], now);

    // 已安装的包体一起检查：共用的资源包只算一次
    public static ResourceCheckResult Plan(LauncherIndex index, IReadOnlyList<ResourceBundle> installed, DateTimeOffset now)
    {
        var names = InstalledPacks.NamesOf(installed);
        if (InstalledPacks.Resolve(index.Current, installed) is not { } current)
        {
            return new ResourceCheckResult(ResourceCheckState.BundleUnknown, now, names, InstalledPacks.LowestOf(installed));
        }

        var local = current.LowestVersion;
        var updates = PlanPacks(current);
        if (updates.Count > 0)
        {
            return new ResourceCheckResult(
                ResourceCheckState.UpdateAvailable, now, names, local, updates[0].ToVersion, updates);
        }

        if (index.Predownload is { } release
            && InstalledPacks.Resolve(release, installed) is { } next
            && PlanPacks(next) is { Count: > 0 } pre)
        {
            return new ResourceCheckResult(
                ResourceCheckState.PredownloadAvailable, now, names, local, pre[0].ToVersion, pre);
        }

        return new ResourceCheckResult(ResourceCheckState.UpToDate, now, names, local, local);
    }

    // 能按版本号比较就比较；比较不了时不同即视为更新
    public static bool IsNewer(string remote, string local) =>
        Version.TryParse(remote, out var r) && Version.TryParse(local, out var l)
            ? r > l
            : !string.Equals(remote, local, StringComparison.OrdinalIgnoreCase);

    private static List<PackPlan> PlanPacks(InstalledPacks installed) =>
        installed.Outdated().Select(p => PlanPack(p, installed.LocalVersionOf(p))).ToList();

    private static PackPlan PlanPack(ResourcePack pack, string localVersion)
    {
        var patch = pack.PatchFrom(localVersion);
        return patch is null
            ? new PackPlan(pack.Name, localVersion, pack.Version, false, pack.Size, 0)
            : new PackPlan(pack.Name, localVersion, pack.Version, true, patch.Size, patch.RequiredDiskSpace ?? 0);
    }
}

// 检查结果与 JSON 互转，保存在设置里
public static class ResourceCheckJson
{
    public static string Write(ResourceCheckResult result)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("state", result.State.ToString());
            writer.WriteString("checkedAt", result.CheckedAt);
            WriteOptional(writer, "bundle", result.Bundle);
            WriteOptional(writer, "localVersion", result.LocalVersion);
            WriteOptional(writer, "targetVersion", result.TargetVersion);
            writer.WriteStartArray("packs");
            foreach (var pack in result.PackPlans)
            {
                writer.WriteStartObject();
                writer.WriteString("pack", pack.Pack);
                writer.WriteString("from", pack.FromVersion);
                writer.WriteString("to", pack.ToVersion);
                writer.WriteBoolean("patch", pack.UsesPatch);
                writer.WriteNumber("download", pack.DownloadBytes);
                writer.WriteNumber("required", pack.RequiredBytes);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static ResourceCheckResult? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !Enum.TryParse<ResourceCheckState>(StringOf(root, "state"), out var state)
                || !root.TryGetProperty("checkedAt", out var time)
                || time.ValueKind != JsonValueKind.String
                || !time.TryGetDateTimeOffset(out var checkedAt))
            {
                return null;
            }

            var packs = new List<PackPlan>();
            if (root.TryGetProperty("packs", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object
                        && StringOf(item, "pack") is { } name
                        && StringOf(item, "from") is { } from
                        && StringOf(item, "to") is { } to)
                    {
                        packs.Add(new PackPlan(
                            name,
                            from,
                            to,
                            item.TryGetProperty("patch", out var patch) && patch.ValueKind == JsonValueKind.True,
                            LongOf(item, "download"),
                            LongOf(item, "required")));
                    }
                }
            }

            return new ResourceCheckResult(
                state,
                checkedAt,
                StringOf(root, "bundle"),
                StringOf(root, "localVersion"),
                StringOf(root, "targetVersion"),
                packs);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void WriteOptional(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }

    private static string? StringOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static long LongOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt64(out var number)
            ? number
            : 0;
}
