using Xiyin.Core.Game;

namespace Xiyin.Core.Resource;

// 任务留在临时目录里的文件；IsReplacing：更新已经开始替换游戏文件，要靠这些文件完成
public sealed record StagedDownload(string Folder, bool IsReplacing);

public sealed class StagedDownloads(IGameInstallStore installs, IGameInstallRequests requests)
{
    // 没有已下载的文件时返回 null
    public StagedDownload? Find(ResourceOperation operation, string? targetVersion)
    {
        if (FolderOf(operation, targetVersion) is not { } folder)
        {
            return null;
        }

        var replacing = operation is ResourceOperation.Update or ResourceOperation.Predownload
            && UpdateJournal.IsReplacing(folder);
        return replacing || HasFiles(folder) ? new StagedDownload(folder, replacing) : null;
    }

    // 任务用的临时目录；确定不了时返回 null
    public string? FolderOf(ResourceOperation operation, string? targetVersion)
    {
        if (operation == ResourceOperation.Install)
        {
            return requests.Get() is { } request ? InstallFolder(Path.GetFullPath(request.Directory)) : null;
        }

        return targetVersion is { Length: > 0 } && installs.Get() is { } info
            ? DownloadDirectory.ForVersion(info.Directory, targetVersion)
            : null;
    }

    // 全新安装删除后目录是空的，安装请求也不再保留
    public void ForgetEmptyInstall()
    {
        if (requests.Get() is { } request
            && (!Directory.Exists(request.Directory) || !Directory.EnumerateFileSystemEntries(request.Directory).Any()))
        {
            requests.Clear();
        }
    }

    // 追加包体时只算本机版本的，不碰下一版本的预下载；全新安装时整个临时目录都是它的
    private static string? InstallFolder(string directory)
    {
        try
        {
            return InstalledPacks.LowestOf(ResourceBundles.ReadFromGame(directory)) is { } version
                ? DownloadDirectory.ForVersion(directory, version)
                : DownloadDirectory.Root(directory);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // 只有进度记录时不算
    private static bool HasFiles(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                && Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                    .Any(f => Path.GetFileName(f) != UpdateJournal.FileName);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
