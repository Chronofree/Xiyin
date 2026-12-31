namespace Xiyin.Core.Storage;

public sealed class DataPaths
{
    public string DataDirectory { get; }

    public string DatabasePath => Path.Combine(DataDirectory, "data.db");

    /// <summary>壁纸缓存目录：官方壁纸保存路径</summary>
    public string WallpaperCacheDirectory => Path.Combine(DataDirectory, "cache", "wallpaper");

    public string VideoFrameCacheDirectory => Path.Combine(DataDirectory, "cache", "video-frame");

    /// <summary>截图缩略图的缓存目录</summary>
    public string ScreenshotThumbnailDirectory => Path.Combine(DataDirectory, "cache", "screenshot-thumb");

    /// <summary>签到物品图标等社区图片的缓存目录</summary>
    public string CommunityImageDirectory => Path.Combine(DataDirectory, "cache", "community-image");

    /// <summary>抽卡五星图标的名称索引</summary>
    public string GachaIconIndexPath => Path.Combine(DataDirectory, "cache", "gacha-icons.json");

    // 活动和卡池的时间
    public string ActivityCachePath => Path.Combine(DataDirectory, "cache", "activity.json");

    /// <summary>更新游戏前备份官方版本记录的目录</summary>
    public string OfficialRecordBackupDirectory => Path.Combine(DataDirectory, "backup", "official-record");

    // 数据库的自动备份
    public string DatabaseBackupDirectory => Path.Combine(DataDirectory, "backup", "database");

    /// <summary>汐音更新包的下载目录</summary>
    public string AppUpdateDirectory => Path.Combine(DataDirectory, "update");

    /// <summary>运行日志的目录</summary>
    public string LogDirectory => Path.Combine(DataDirectory, "logs");

    public DataPaths(string appDirectory, string fallbackDirectory)
    {
        var portable = Path.Combine(appDirectory, "data");
        DataDirectory = IsWritable(portable) ? portable : EnsureDirectory(fallbackDirectory);
    }

    // appDirectory：安装更新时程序从 _update 运行，要传入程序目录
    public static DataPaths CreateDefault(string? appDirectory = null) => new(
        appDirectory ?? AppContext.BaseDirectory,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Xiyin")
        );

    private static bool IsWritable(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var probe = Path.Combine(directory, ".write-test");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string EnsureDirectory(string directory)
    {
        Directory.CreateDirectory(directory);
        return directory;
    }
}