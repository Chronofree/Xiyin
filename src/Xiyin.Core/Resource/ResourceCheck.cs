using System.Text;
using System.Text.Json;
using Xiyin.Core.Common;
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

// 一个资源包要做的事：有补丁用补丁，没有就下载完整资源包；RequiredBytes 是合成时额外需要的空间（最大的单个文件）
public sealed record PackPlan(
    string Pack,
    string FromVersion,
    string ToVersion,
    bool UsesPatch,
    long DownloadBytes,
    long RequiredBytes);

// 精简模式的下载量和所需空间
public sealed record MinimalSizes(long DownloadBytes, long RequiredBytes)
{
    // 一个补丁清单在精简模式下要下载的量，和合成出的最大单个文件
    public static (long Download, long MaxFile) Of(PatchManifest manifest)
    {
        var groups = manifest.GroupsFor(ResourceMode.Minimal).ToList();
        var diffs = groups.Select(g => g.Diff).ToHashSet(StringComparer.Ordinal);
        var whole = manifest.WholeFilesFor(ResourceMode.Minimal).ToList();
        var download = manifest.Files.Where(f => diffs.Contains(f.File.Dest)).Sum(f => f.File.Size)
            + whole.Sum(f => f.File.Size);
        var maxFile = groups.SelectMany(g => g.Targets).Select(t => t.Size)
            .Concat(whole.Select(f => f.File.Size))
            .DefaultIfEmpty()
            .Max();
        return (download, maxFile);
    }
}

// Bundle：参与检查的包体，多个时用逗号分隔；LocalVersion：其中最低的版本
// Minimal：补丁清单有精简标记时才有
public sealed record ResourceCheckResult(
    ResourceCheckState State,
    DateTimeOffset CheckedAt,
    string? Bundle = null,
    string? LocalVersion = null,
    string? TargetVersion = null,
    IReadOnlyList<PackPlan>? Packs = null,
    MinimalSizes? Minimal = null)
{
    public IReadOnlyList<PackPlan> PackPlans => Packs ?? [];

    // 官方当前开放的版本；没读到清单时为 null
    public string? OnlineVersion => State switch
    {
        ResourceCheckState.UpdateAvailable => TargetVersion,
        ResourceCheckState.UpToDate or ResourceCheckState.PredownloadAvailable => LocalVersion,
        _ => null,
    };

    public long DownloadBytes => PackPlans.Sum(p => p.DownloadBytes);

    // 下载的文件 + 最大的单个文件，与官方启动器的“所需空间”一致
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

    // 同一个大版本内的小更新，例如 4.0.0 → 4.0.1；认不出版本号时不算
    public static bool IsMinorUpdate(string? from, string? to) =>
        Version.TryParse(from, out var f) && Version.TryParse(to, out var t)
        && f.Major == t.Major && f.Minor == t.Minor;

    private static List<PackPlan> PlanPacks(InstalledPacks installed) =>
        installed.Outdated().Select(p => PlanPack(p, installed.LocalVersionOf(p))).ToList();

    private static PackPlan PlanPack(ResourcePack pack, string localVersion)
    {
        var patch = pack.PatchFrom(localVersion);
        return patch is null
            ? new PackPlan(pack.Name, localVersion, pack.Version, false, pack.Size, 0)
            : new PackPlan(pack.Name, localVersion, pack.Version, true, patch.Size, patch.MaxFileSize ?? 0);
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
            if (result.Minimal is { } minimal)
            {
                writer.WriteStartObject("minimal");
                writer.WriteNumber("download", minimal.DownloadBytes);
                writer.WriteNumber("required", minimal.RequiredBytes);
                writer.WriteEndObject();
            }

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
                || !Enum.TryParse<ResourceCheckState>(root.ReadString("state"), out var state)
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
                        && item.ReadString("pack") is { } name
                        && item.ReadString("from") is { } from
                        && item.ReadString("to") is { } to)
                    {
                        packs.Add(new PackPlan(
                            name,
                            from,
                            to,
                            item.TryGetProperty("patch", out var patch) && patch.ValueKind == JsonValueKind.True,
                            item.ReadLong("download") ?? 0,
                            item.ReadLong("required") ?? 0));
                    }
                }
            }

            return new ResourceCheckResult(
                state,
                checkedAt,
                root.ReadString("bundle"),
                root.ReadString("localVersion"),
                root.ReadString("targetVersion"),
                packs,
                root.TryGetProperty("minimal", out var minimal) && minimal.ValueKind == JsonValueKind.Object
                    ? new MinimalSizes(minimal.ReadLong("download") ?? 0, minimal.ReadLong("required") ?? 0)
                    : null);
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
}
