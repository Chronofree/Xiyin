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
    public static void RemoveVersion(string gameDirectory, string version)
    {
        TryDelete(ForVersion(gameDirectory, version));
        var root = Root(gameDirectory);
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
