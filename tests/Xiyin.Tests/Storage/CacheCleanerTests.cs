using Xiyin.Core.Game;
using Xiyin.Core.Storage;

namespace Xiyin.Tests.Storage;

public sealed class CacheCleanerTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly DataPaths _paths;
    private readonly CacheCleaner _cleaner;

    public CacheCleanerTests()
    {
        var app = Path.Combine(_root, "app");
        Directory.CreateDirectory(app);
        _paths = new DataPaths(app, Path.Combine(_root, "fallback"));
        _cleaner = new CacheCleaner(_paths);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static string Write(string directory, string name, int length)
    {
        var path = Path.Combine(directory, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[length]);
        return path;
    }

    [Fact]
    public void 没有缓存目录_大小为0_清除不出错()
    {
        Assert.Equal(0, _cleaner.Measure().Total);
        Assert.Equal(new CacheClearResult(0, 0), _cleaner.Clear());
    }

    [Fact]
    public void 统计四个缓存目录_包括子文件夹_不算数据库()
    {
        Write(_paths.WallpaperCacheDirectory, Path.Combine("30800", "bg.mp4"), 100);
        Write(_paths.VideoFrameCacheDirectory, "a.png", 20);
        Write(_paths.ScreenshotThumbnailDirectory, "b.jpg", 30);
        Write(_paths.CommunityImageDirectory, "c.png", 40);
        Write(_paths.DataDirectory, "data.db", 1000);

        Assert.Equal(190, _cleaner.Measure().Total);
    }

    [Fact]
    public void 分类统计_第一帧算进壁纸()
    {
        Write(_paths.WallpaperCacheDirectory, "bg.mp4", 100);
        Write(_paths.VideoFrameCacheDirectory, "a.jpg", 20);
        Write(_paths.ScreenshotThumbnailDirectory, "b.jpg", 30);
        Write(_paths.CommunityImageDirectory, "c.png", 40);

        var usage = _cleaner.Measure();

        Assert.Equal(new CacheUsage(120, 40, 30), usage);
        Assert.Equal(190, usage.Total);
        Assert.Equal(120, usage[CacheKind.Wallpaper]);
        Assert.Equal(40, usage[CacheKind.CommunityImage]);
        Assert.Equal(30, usage[CacheKind.Screenshot]);
    }

    [Fact]
    public void 只清除一类_其他不动()
    {
        Write(_paths.WallpaperCacheDirectory, "bg.mp4", 100);
        Write(_paths.VideoFrameCacheDirectory, "a.jpg", 20);
        Write(_paths.ScreenshotThumbnailDirectory, "b.jpg", 30);
        Write(_paths.CommunityImageDirectory, "c.png", 40);

        Assert.Equal(new CacheClearResult(40, 0), _cleaner.ClearKind(CacheKind.CommunityImage));
        Assert.Equal(new CacheUsage(120, 0, 30), _cleaner.Measure());

        Assert.Equal(new CacheClearResult(120, 0), _cleaner.ClearKind(CacheKind.Wallpaper));
        Assert.Equal(new CacheUsage(0, 0, 30), _cleaner.Measure());
    }

    [Fact]
    public void 清除只删缓存_保留缓存目录_不动数据库和备份()
    {
        Write(_paths.WallpaperCacheDirectory, Path.Combine("30800", "bg.mp4"), 100);
        Write(_paths.CommunityImageDirectory, "c.png", 40);
        var database = Write(_paths.DataDirectory, "data.db", 1000);
        var backup = Write(_paths.OfficialRecordBackupDirectory, "record.json", 10);

        var result = _cleaner.Clear();

        Assert.Equal(new CacheClearResult(140, 0), result);
        Assert.Equal(0, _cleaner.Measure().Total);
        Assert.True(Directory.Exists(_paths.WallpaperCacheDirectory));
        Assert.False(Directory.Exists(Path.Combine(_paths.WallpaperCacheDirectory, "30800")));
        Assert.True(File.Exists(database));
        Assert.True(File.Exists(backup));
    }

    [Fact]
    public void 正在使用的文件跳过_其他照删()
    {
        var busy = Write(_paths.WallpaperCacheDirectory, "bg.mp4", 100);
        Write(_paths.ScreenshotThumbnailDirectory, "b.jpg", 30);

        CacheClearResult result;
        using (new FileStream(busy, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = _cleaner.Clear();
        }

        Assert.Equal(new CacheClearResult(30, 1), result);
        Assert.True(File.Exists(busy));
    }

    [Fact]
    public void 文字()
    {
        Assert.Equal("暂无缓存", CacheText.Summary(0));
        Assert.Equal("已占用 126 MB，清除后将在需要时重新获取", CacheText.Summary(126L * 1024 * 1024));

        Assert.Equal("暂无缓存", CacheText.Detail(CacheKind.CommunityImage, 0));
        Assert.Equal("已占用 126 MB", CacheText.Detail(CacheKind.Wallpaper, 126L * 1024 * 1024));
        Assert.Equal("已占用 126 MB，包括角色头像、武器图标与签到物品图标", CacheText.Detail(CacheKind.CommunityImage, 126L * 1024 * 1024));

        Assert.Equal(new Notice(NoticeKind.Info, "暂无可清除的缓存", ""), CacheText.Cleared(new CacheClearResult(0, 0)));
        Assert.Equal(new Notice(NoticeKind.Success, "已清除 120 MB", ""), CacheText.Cleared(new CacheClearResult(120L * 1024 * 1024, 0)));
        Assert.Equal(new Notice(NoticeKind.Success, "已清除 120 MB", "2 个文件正在使用，未能清除"),
            CacheText.Cleared(new CacheClearResult(120L * 1024 * 1024, 2)));
        Assert.Equal("缓存正在使用", CacheText.Cleared(new CacheClearResult(0, 1)).Title);
    }
}
