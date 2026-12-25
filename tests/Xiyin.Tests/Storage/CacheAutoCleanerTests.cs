using Xiyin.Core.Storage;
using Xiyin.Core.Wallpaper;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Storage;

public sealed class CacheAutoCleanerTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 25, 4, 0, 0, TimeSpan.Zero);

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly DataPaths _paths;
    private readonly InMemorySettingStore _settings = new();
    private readonly WallpaperSettings _wallpapers;
    private readonly ManualTimeProvider _time = new(Start);
    private readonly CacheAutoCleaner _cleaner;

    public CacheAutoCleanerTests()
    {
        var app = Path.Combine(_root, "app");
        Directory.CreateDirectory(app);
        _paths = new DataPaths(app, Path.Combine(_root, "fallback"));
        _wallpapers = new WallpaperSettings(_settings);
        _cleaner = new CacheAutoCleaner(_paths, _settings, _wallpapers, _time);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static string Write(string directory, string name, DateTimeOffset lastUsed)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        File.WriteAllBytes(path, new byte[10]);
        File.SetLastWriteTimeUtc(path, lastUsed.UtcDateTime);
        return path;
    }

    private void UseCustomWallpaper(string name)
    {
        var path = Write(_root, name, Start);
        _wallpapers.Save(new WallpaperOptions(WallpaperSource.Custom, path));
    }

    private void RunAt(double days)
    {
        _time.Now = Start.AddDays(days);
        Assert.NotNull(_cleaner.RunIfDue());
    }

    [Fact]
    public void 第一次运行_很久以前的文件也不删_30天后才删()
    {
        var old = Write(_paths.CommunityImageDirectory, "old.png", Start.AddDays(-90));

        RunAt(0);
        RunAt(29);
        Assert.True(File.Exists(old));

        RunAt(30);
        Assert.False(File.Exists(old));
    }

    [Fact]
    public void 只删30天没用过的图片和缩略图()
    {
        RunAt(0);
        var oldImage = Write(_paths.CommunityImageDirectory, "old.png", Start);
        var usedImage = Write(_paths.CommunityImageDirectory, "used.png", Start.AddDays(20));
        var oldThumbnail = Write(_paths.ScreenshotThumbnailDirectory, "old.jpg", Start);
        var usedThumbnail = Write(_paths.ScreenshotThumbnailDirectory, "used.jpg", Start.AddDays(20));

        _time.Now = Start.AddDays(31);

        Assert.Equal(new CacheClearResult(20, 0), _cleaner.RunIfDue());
        Assert.False(File.Exists(oldImage));
        Assert.False(File.Exists(oldThumbnail));
        Assert.True(File.Exists(usedImage));
        Assert.True(File.Exists(usedThumbnail));
    }

    [Fact]
    public void 一天只清理一次()
    {
        RunAt(0);

        _time.Now = Start.AddHours(23);
        Assert.Null(_cleaner.RunIfDue());

        _time.Now = Start.AddHours(24);
        Assert.NotNull(_cleaner.RunIfDue());
    }

    [Fact]
    public void 系统时间被调回过去_照常运行()
    {
        RunAt(0);
        RunAt(-10);
    }

    [Fact]
    public void 正在用官方壁纸_不删()
    {
        var video = Write(_paths.WallpaperCacheDirectory, "bg.mp4", Start.AddDays(-90));
        RunAt(0);
        RunAt(60);

        Assert.True(File.Exists(video));
    }

    [Fact]
    public void 自选壁纸的文件不见了_官方壁纸还在用_不删()
    {
        var video = Write(_paths.WallpaperCacheDirectory, "bg.mp4", Start.AddDays(-90));
        _wallpapers.Save(new WallpaperOptions(WallpaperSource.Custom, Path.Combine(_root, "missing.png")));
        RunAt(0);
        RunAt(60);

        Assert.True(File.Exists(video));
    }

    [Fact]
    public void 换成自选壁纸_官方壁纸30天后删除()
    {
        var video = Write(_paths.WallpaperCacheDirectory, "bg.mp4", Start.AddDays(-90));
        RunAt(0);
        RunAt(60);
        UseCustomWallpaper("custom.png");

        RunAt(89);
        Assert.True(File.Exists(video));

        RunAt(90);
        Assert.False(File.Exists(video));
    }

    [Fact]
    public void 自选视频的第一帧_使用时不删_换回官方后删除()
    {
        var frame = Write(_paths.VideoFrameCacheDirectory, "frame.jpg", Start);
        UseCustomWallpaper("custom.mp4");
        RunAt(0);
        RunAt(40);
        Assert.True(File.Exists(frame));

        _wallpapers.Save(new WallpaperOptions());
        RunAt(41);
        Assert.False(File.Exists(frame));
    }

    [Fact]
    public void 自选壁纸的原文件不会被删()
    {
        UseCustomWallpaper("custom.png");
        RunAt(0);
        RunAt(90);

        Assert.True(File.Exists(Path.Combine(_root, "custom.png")));
    }

    [Fact]
    public void 默认打开_关闭后不清理_重新打开从当天算起()
    {
        Assert.True(_cleaner.Enabled);
        RunAt(0);
        var old = Write(_paths.CommunityImageDirectory, "old.png", Start);

        _cleaner.Enabled = false;
        _time.Now = Start.AddDays(40);
        Assert.Null(_cleaner.RunIfDue());
        Assert.False(_cleaner.Enabled);

        _cleaner.Enabled = true;
        RunAt(41);
        Assert.True(File.Exists(old));

        RunAt(70);
        Assert.False(File.Exists(old));
    }
}
