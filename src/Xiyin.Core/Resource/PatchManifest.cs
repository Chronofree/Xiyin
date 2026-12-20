using System.Text.Json;

namespace Xiyin.Core.Resource;

// 补丁清单里要下载的文件；FromFolder 不为空时从完整资源包目录下载（整个替换的文件）
public sealed record PatchFile(ResourceFile File, string? FromFolder);

// 一组补丁：Diff 用游戏目录里的 Sources 合成出 Targets
public sealed record PatchGroup(string Diff, IReadOnlyList<ResourceFile> Sources, IReadOnlyList<ResourceFile> Targets);

// MinimalExcludes：精简模式跳过的路径前缀
public sealed record PatchManifest(
    IReadOnlyList<PatchFile> Files,
    IReadOnlyList<string> DeleteFiles,
    IReadOnlyList<PatchGroup> Groups,
    IReadOnlyList<string> MinimalExcludes)
{
    public IEnumerable<PatchFile> DiffFiles => Files.Where(f => Groups.Any(g => g.Diff == f.File.Dest));

    // 不属于任何一组的文件，下载后直接放进游戏目录
    public IEnumerable<PatchFile> WholeFiles => Files.Where(f => Groups.All(g => g.Diff != f.File.Dest));

    public bool IsSkipped(string dest, ResourceMode mode) =>
        mode == ResourceMode.Minimal
        && MinimalExcludes.Any(prefix => dest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    // 目标文件全部被跳过的组才跳过
    public IEnumerable<PatchGroup> GroupsFor(ResourceMode mode) =>
        Groups.Where(g => !g.Targets.All(t => IsSkipped(t.Dest, mode)));

    public IEnumerable<PatchFile> WholeFilesFor(ResourceMode mode) =>
        WholeFiles.Where(f => !IsSkipped(f.File.Dest, mode));
}

public static class PatchManifestParser
{
    public static PatchManifest? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("resource", out var resource)
                || resource.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var files = new List<PatchFile>();
            foreach (var item in resource.EnumerateArray())
            {
                if (ResourceFileList.ParseFile(item) is { } file)
                {
                    files.Add(new PatchFile(file, FromFolderOf(item)));
                }
            }

            var deletes = new List<string>();
            if (root.TryGetProperty("deleteFiles", out var deleteList) && deleteList.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in deleteList.EnumerateArray())
                {
                    var dest = item.ValueKind switch
                    {
                        JsonValueKind.String => item.GetString(),
                        JsonValueKind.Object when item.TryGetProperty("dest", out var d) && d.ValueKind == JsonValueKind.String => d.GetString(),
                        _ => null,
                    };
                    if (dest is not null && ResourcePaths.IsSafeRelative(dest))
                    {
                        deletes.Add(dest);
                    }
                }
            }

            var groups = new List<PatchGroup>();
            if (root.TryGetProperty("groupInfos", out var groupList) && groupList.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in groupList.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object
                        && item.TryGetProperty("dest", out var diff)
                        && diff.ValueKind == JsonValueKind.String
                        && diff.GetString() is { } diffName
                        && ResourcePaths.IsSafeRelative(diffName)
                        && FilesOf(item, "dstFiles") is { Count: > 0 } targets)
                    {
                        groups.Add(new PatchGroup(diffName, FilesOf(item, "srcFiles"), targets));
                    }
                }
            }

            return new PatchManifest(files, deletes, groups, MinimalExcludesOf(root));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static List<ResourceFile> FilesOf(JsonElement element, string name)
    {
        var result = new List<ResourceFile>();
        if (element.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (ResourceFileList.ParseFile(item) is { } file)
                {
                    result.Add(file);
                }
            }
        }

        return result;
    }

    // tagGroups.min.exclude_prefixes
    private static List<string> MinimalExcludesOf(JsonElement root)
    {
        var result = new List<string>();
        if (root.TryGetProperty("tagGroups", out var tags)
            && tags.ValueKind == JsonValueKind.Object
            && tags.TryGetProperty("min", out var min)
            && min.ValueKind == JsonValueKind.Object
            && min.TryGetProperty("exclude_prefixes", out var list)
            && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String
                    && item.GetString() is { Length: > 0 } prefix
                    && !prefix.Contains("..", StringComparison.Ordinal)
                    && !Path.IsPathRooted(prefix))
                {
                    result.Add(prefix.Replace('\\', '/'));
                }
            }
        }

        return result;
    }

    private static string? FromFolderOf(JsonElement element) =>
        element.TryGetProperty("fromFolder", out var value)
        && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 } text
            ? text
            : null;
}
