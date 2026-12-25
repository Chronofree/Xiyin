using System.Text;
using System.Text.Json;
using Xiyin.Core.Game;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Resource;

// 安装请求：界面保存，后台进程按它执行；关掉汐音再打开也能接着装。目录已有游戏时是追加包体
public sealed record GameInstallRequest(string Directory, IReadOnlyList<string> Bundles);

public interface IGameInstallRequests
{
    GameInstallRequest? Get();

    void Set(GameInstallRequest request);

    void Clear();
}

public sealed class GameInstallRequests(ISettingStore settings) : IGameInstallRequests
{
    public GameInstallRequest? Get() => GameInstallRequestJson.Parse(settings.Get(SettingKeys.ResourceInstall));

    public void Set(GameInstallRequest request) => settings.Set(SettingKeys.ResourceInstall, GameInstallRequestJson.Write(request));

    public void Clear() => settings.Set(SettingKeys.ResourceInstall, "");
}

public static class GameInstallRequestJson
{
    public static string Write(GameInstallRequest request)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("directory", request.Directory);
            writer.WriteStartArray("bundles");
            foreach (var bundle in request.Bundles)
            {
                writer.WriteStringValue(bundle);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static GameInstallRequest? Parse(string? json)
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
                || !root.TryGetProperty("directory", out var directory)
                || directory.ValueKind != JsonValueKind.String
                || directory.GetString() is not { Length: > 0 } path
                || !root.TryGetProperty("bundles", out var list)
                || list.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var bundles = list.EnumerateArray()
                .Where(b => b.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(b.GetString()))
                .Select(b => b.GetString()!)
                .ToList();
            return bundles.Count == 0 ? null : new GameInstallRequest(path, bundles);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

// 对话框里的一个包体；Size：勾选它还要下载多少（已有的资源包不算）
public sealed record BundleOption(string Name, string DisplayName, bool Installed, long Size);

public static class GameInstallPlanner
{
    private static readonly string[] QualityOrder = ["UHD", "HD", "SD"];

    // 清单里的全部包体，按清晰度从高到低
    public static IReadOnlyList<BundleOption> Options(ResourceRelease release, IReadOnlyList<ResourceBundle> installed)
    {
        var installedNames = installed.Where(b => b.Version is not null).Select(b => b.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return release.Bundles.Keys
            .Where(name => release.PacksOf(name) is not null)
            .OrderBy(Rank)
            .Select(name => new BundleOption(
                name,
                new ResourceBundle(name, name.ToLowerInvariant()).DisplayName,
                installedNames.Contains(name),
                installedNames.Contains(name) ? 0 : DownloadSize(release, [name], installed)))
            .ToList();
    }

    // 选中的包体要下载的资源包：共用的只算一次，已安装包体里有的不算；清单里找不到时返回 null
    public static IReadOnlyList<ResourcePack>? PacksToDownload(
        ResourceRelease release, IEnumerable<string> bundles, IEnumerable<ResourceBundle> installed)
    {
        var have = PackNames(release, installed.Where(b => b.Version is not null).Select(b => b.Name));
        var result = new List<ResourcePack>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var bundle in bundles)
        {
            if (release.PacksOf(bundle) is not { } packs)
            {
                return null;
            }

            result.AddRange(packs.Where(p => !have.Contains(p.Name) && seen.Add(p.Name)));
        }

        return result;
    }

    public static long DownloadSize(ResourceRelease release, IEnumerable<string> bundles, IEnumerable<ResourceBundle> installed) =>
        PacksToDownload(release, bundles, installed)?.Sum(SizeOf) ?? 0;

    // 只有这个包体在用的资源包，别的已安装包体也用的不算；清单里找不到时返回 null
    public static IReadOnlyList<ResourcePack>? ExclusivePacks(
        ResourceRelease release, string bundle, IEnumerable<ResourceBundle> installed) =>
        PacksToDownload(release, [bundle], installed.Where(b => !b.Name.Equals(bundle, StringComparison.OrdinalIgnoreCase)));

    // 删除这个包体大约能释放多少
    public static long ExclusiveSize(ResourceRelease release, string bundle, IEnumerable<ResourceBundle> installed) =>
        ExclusivePacks(release, bundle, installed)?.Sum(SizeOf) ?? 0;

    public static long SizeOf(ResourcePack pack) => pack.UncompressedSize > 0 ? pack.UncompressedSize : pack.Size;

    private static HashSet<string> PackNames(ResourceRelease release, IEnumerable<string> bundles) =>
        bundles.SelectMany(b => release.PacksOf(b) ?? Array.Empty<ResourcePack>()).Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static int Rank(string name)
    {
        var index = Array.FindIndex(QualityOrder, q => q.Equals(name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 ? index : QualityOrder.Length;
    }
}

public enum InstallTargetStatus
{
    Ok,
    Resume,
    NotEmpty,
    ExistingGame,
    Invalid,
}

// 安装位置：默认在所选文件夹下新建 Wuthering Waves Game，和官方启动器的结构一样
public static class InstallTarget
{
    public static string Resolve(string picked, bool createSubfolder)
    {
        var path = Path.GetFullPath(picked);
        var name = Path.GetFileName(path.TrimEnd('\\', '/'));
        return createSubfolder && !name.Equals(GameDirectory.GameFolderName, StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(path, GameDirectory.GameFolderName)
            : path;
    }

    // pending：上次没装完的请求，同一个目录时可以接着装
    public static InstallTargetStatus Check(string target, GameInstallRequest? pending)
    {
        if (!Path.IsPathFullyQualified(target))
        {
            return InstallTargetStatus.Invalid;
        }

        var full = Path.GetFullPath(target);
        if (string.Equals(Path.GetPathRoot(full), full, StringComparison.OrdinalIgnoreCase))
        {
            return InstallTargetStatus.Invalid;
        }

        if (GameDirectory.IsValid(full))
        {
            return InstallTargetStatus.ExistingGame;
        }

        if (!Directory.Exists(full))
        {
            return InstallTargetStatus.Ok;
        }

        if ((pending is not null && SamePath(pending.Directory, full))
            || Directory.Exists(DownloadDirectory.Root(full)))
        {
            return InstallTargetStatus.Resume;
        }

        return Directory.EnumerateFileSystemEntries(full).Any() ? InstallTargetStatus.NotEmpty : InstallTargetStatus.Ok;
    }

    public static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
}

public static class DiskSpace
{
    // 目录还不存在时按所在磁盘算；读不到返回 null
    public static long? FreeBytes(string path)
    {
        try
        {
            return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
