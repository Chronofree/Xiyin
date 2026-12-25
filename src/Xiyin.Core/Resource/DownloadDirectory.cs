namespace Xiyin.Core.Resource;

// 临时目录：游戏目录下的 XiyinDownload\<目标版本>，与游戏同一块磁盘
public static class DownloadDirectory
{
    public const string FolderName = "XiyinDownload";

    public static string Root(string gameDirectory) => Path.Combine(gameDirectory, FolderName);

    public static string ForVersion(string gameDirectory, string version) =>
        Path.Combine(Root(gameDirectory), version);

    // 删除其他版本的子文件夹，删不掉的跳过
    public static void RemoveOthers(string gameDirectory, string keepVersion)
    {
        var root = Root(gameDirectory);
        if (!Directory.Exists(root))
        {
            return;
        }

        foreach (var folder in Directory.EnumerateDirectories(root))
        {
            if (!string.Equals(Path.GetFileName(folder), keepVersion, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(folder);
            }
        }
    }

    public static void RemoveAll(string gameDirectory) => TryDelete(Root(gameDirectory));

    // 删除这个版本的文件夹；临时目录空了就一起删
    public static void RemoveVersion(string gameDirectory, string version) => Remove(ForVersion(gameDirectory, version));

    // 删除整个临时目录或其中一个版本，别的文件夹不删；删干净时返回 true
    public static bool Remove(string folder)
    {
        if (RootOf(folder) is not { } root)
        {
            return false;
        }

        TryDelete(folder);
        RemoveIfEmpty(root);
        return !Directory.Exists(folder);
    }

    // 两个文件夹相同，或一个在另一个里面
    public static bool Overlaps(string a, string b)
    {
        var first = WithSeparator(a);
        var second = WithSeparator(b);
        return first.StartsWith(second, StringComparison.OrdinalIgnoreCase)
            || second.StartsWith(first, StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

    private static string WithSeparator(string folder) => Normalize(folder) + Path.DirectorySeparatorChar;

    private static string? RootOf(string folder)
    {
        var full = Normalize(folder);
        if (IsRoot(full))
        {
            return full;
        }

        return Path.GetDirectoryName(full) is { } parent && IsRoot(parent) ? parent : null;
    }

    private static bool IsRoot(string folder) =>
        string.Equals(Path.GetFileName(folder), FolderName, StringComparison.OrdinalIgnoreCase);

    private static void RemoveIfEmpty(string root)
    {
        try
        {
            if (Directory.Exists(root) && !Directory.EnumerateFileSystemEntries(root).Any())
            {
                Directory.Delete(root);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
