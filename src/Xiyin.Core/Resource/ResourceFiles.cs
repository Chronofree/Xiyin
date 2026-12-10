using System.Text.Json;

namespace Xiyin.Core.Resource;

// End 包含在内
public sealed record FileChunk(long Start, long End, string Md5)
{
    public long Length => End - Start + 1;
}

// 资源包清单里的一个文件；Dest 是相对游戏目录的路径
public sealed record ResourceFile(string Dest, string Md5, long Size, IReadOnlyList<FileChunk> Chunks);

public static class ResourceFileList
{
    public static IReadOnlyList<ResourceFile>? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("resource", out var list)
                || list.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var files = new List<ResourceFile>();
            foreach (var item in list.EnumerateArray())
            {
                if (ParseFile(item) is { } file)
                {
                    files.Add(file);
                }
            }

            return files;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static ResourceFile? ParseFile(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object
            || StringOf(element, "dest") is not { } dest
            || !ResourcePaths.IsSafeRelative(dest)
            || StringOf(element, "md5") is not { } md5
            || !element.TryGetProperty("size", out var sizeValue)
            || !sizeValue.TryGetInt64(out var size)
            || size < 0)
        {
            return null;
        }

        return new ResourceFile(dest, md5.ToLowerInvariant(), size, ChunksOf(element, size));
    }

    // 分块必须从 0 开始、首尾相接、正好覆盖整个文件，否则当作不分块
    private static IReadOnlyList<FileChunk> ChunksOf(JsonElement element, long size)
    {
        if (!element.TryGetProperty("chunkInfos", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var chunks = new List<FileChunk>();
        long expected = 0;
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("start", out var startValue)
                || !startValue.TryGetInt64(out var start)
                || !item.TryGetProperty("end", out var endValue)
                || !endValue.TryGetInt64(out var end)
                || StringOf(item, "md5") is not { } md5
                || start != expected
                || end < start)
            {
                return [];
            }

            chunks.Add(new FileChunk(start, end, md5.ToLowerInvariant()));
            expected = end + 1;
        }

        return expected == size ? chunks : [];
    }

    private static string? StringOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 } text
            ? text
            : null;
}

public static class ResourcePaths
{
    // 清单里的路径只能是相对路径，不能跳出目录
    public static bool IsSafeRelative(string dest)
    {
        if (string.IsNullOrWhiteSpace(dest) || Path.IsPathRooted(dest) || dest.Contains(':'))
        {
            return false;
        }

        return dest.Split('/', '\\').All(part => part is not ("" or "." or ".."));
    }

    public static string Resolve(string root, string dest) =>
        Path.Combine(root, dest.Replace('/', Path.DirectorySeparatorChar));
}

public static class ResourceUrls
{
    // 下载服务器 + 资源包目录 + 文件路径（逐段转义），空的部分跳过
    public static string Build(string cdn, string baseUrl, string dest)
    {
        var path = string.Join('/', dest.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString));
        return string.Join('/', new[] { cdn.TrimEnd('/'), baseUrl.Trim('/'), path }.Where(p => p.Length > 0));
    }
}
