using Xiyin.Core.Game;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Resource;

public enum UninstallBlock
{
    None,
    NotGameDirectory,
    ContainsXiyin,
    GameRunning,
    LauncherRunning,
    TaskRunning,
}

// FailedFiles：删不掉的文件数（被占用等）
public sealed record UninstallResult(long FreedBytes, int FailedFiles);

// 卸载游戏：只删确实是游戏目录的文件夹；默认保留 Client\Saved（截图、游戏设置、日志）
public static class GameUninstaller
{
    public static readonly string SavedFolder = Path.Combine("Client", "Saved");

    public static UninstallBlock Check(
        string directory, string appDirectory, string dataDirectory, bool gameRunning, bool launcherRunning, bool taskRunning)
    {
        if (!GameDirectory.IsValid(directory))
        {
            return UninstallBlock.NotGameDirectory;
        }

        if (IsInside(appDirectory, directory) || IsInside(dataDirectory, directory))
        {
            return UninstallBlock.ContainsXiyin;
        }

        return gameRunning ? UninstallBlock.GameRunning
            : launcherRunning ? UninstallBlock.LauncherRunning
            : taskRunning ? UninstallBlock.TaskRunning
            : UninstallBlock.None;
    }

    // 卸载能释放的空间
    public static long Measure(string directory, bool keepSaved) =>
        FilesToDelete(directory, keepSaved).Sum(f => SafeLength(f));

    public static UninstallResult Uninstall(string directory, bool keepSaved)
    {
        var result = DeleteFiles(FilesToDelete(directory, keepSaved));
        RemoveEmptyFolders(directory, keepSaved);
        return result;
    }

    // 逐个删除，删不掉的跳过并计数
    public static UninstallResult DeleteFiles(IEnumerable<string> files)
    {
        long freed = 0;
        var failed = 0;
        foreach (var file in files)
        {
            try
            {
                var length = new FileInfo(file).Length;
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
                freed += length;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                failed++;
            }
        }

        return new UninstallResult(freed, failed);
    }

    // child 在 parent 里面（或就是它）
    public static bool IsInside(string child, string parent)
    {
        var c = Path.GetFullPath(child).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var p = Path.GetFullPath(parent).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        return c.StartsWith(p, StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> FilesToDelete(string directory, bool keepSaved)
    {
        var saved = Path.Combine(directory, SavedFolder);
        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Where(f => !(keepSaved && IsInside(f, saved)))
            : Enumerable.Empty<string>();
    }

    // 从最深的开始删空文件夹；保留 Saved 时它和它的上级不删
    private static void RemoveEmptyFolders(string directory, bool keepSaved)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        var saved = Path.Combine(directory, SavedFolder);
        var folders = Directory.GetDirectories(directory, "*", SearchOption.AllDirectories)
            .Where(d => !(keepSaved && (IsInside(d, saved) || IsInside(saved, d))))
            .OrderByDescending(d => d.Length)
            .Append(directory);
        foreach (var folder in folders)
        {
            try
            {
                if (!Directory.EnumerateFileSystemEntries(folder).Any())
                {
                    Directory.Delete(folder);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private static long SafeLength(string file)
    {
        try
        {
            return new FileInfo(file).Length;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}

// 卸载前的检查和卸载后清掉汐音记下的游戏信息；界面在后台线程调用
public sealed class GameUninstallService(
    ISettingStore settings,
    IGameInstallRequests requests,
    IGameProcessMonitor game,
    IOfficialLauncherMonitor launcher,
    DataPaths paths,
    string? appDirectory = null)
{
    private readonly string _appDirectory = appDirectory ?? AppContext.BaseDirectory;

    public UninstallBlock Check(string directory, bool taskRunning) =>
        GameUninstaller.Check(
            directory, _appDirectory, paths.DataDirectory, game.IsRunning(), launcher.IsRunning(directory), taskRunning);

    public UninstallResult Uninstall(string directory, bool keepSaved)
    {
        var result = GameUninstaller.Uninstall(directory, keepSaved);
        settings.Set(SettingKeys.GameDirectory, "");
        settings.Set(SettingKeys.GameInstallInfo, "");
        if (requests.Get() is { } pending && InstallTarget.SamePath(pending.Directory, directory))
        {
            requests.Clear();
        }

        return result;
    }
}

public static class UninstallText
{
    public static string? Blocked(UninstallBlock block) => block switch
    {
        UninstallBlock.NotGameDirectory => "该文件夹中未找到游戏，为避免误删，已停止卸载。",
        UninstallBlock.ContainsXiyin => "汐音的程序或数据文件夹位于游戏文件夹中，卸载时会一并删除。请先将汐音移出游戏文件夹。",
        UninstallBlock.GameRunning => "游戏正在运行，退出游戏后再卸载。",
        UninstallBlock.LauncherRunning => "官方启动器正在运行，关闭后再卸载。",
        UninstallBlock.TaskRunning => "资源任务正在进行，请在完成或取消后再卸载。",
        _ => null,
    };

    public static Notice Finished(UninstallResult result) => result.FailedFiles > 0
        ? new Notice(NoticeKind.Warning, $"已释放 {ResourceText.Size(result.FreedBytes)}", $"{result.FailedFiles} 个文件正在使用，未能删除。")
        : new Notice(NoticeKind.Success, "游戏已卸载", $"已释放 {ResourceText.Size(result.FreedBytes)}。");

    // 管理包体对话框里删完后的一行
    public static string BundleRemoved(string displayName, UninstallResult result) =>
        $"已删除“{displayName}”，释放 {ResourceText.Size(result.FreedBytes)}"
        + (result.FailedFiles > 0 ? $"；{result.FailedFiles} 个文件正在使用，未能删除" : "");
}
