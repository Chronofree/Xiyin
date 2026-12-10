using Xiyin.Core.Wallpaper;

namespace Xiyin.Tests.Wallpaper;

public sealed class VideoFrameCacheTests : IDisposable
{
    private const string Video = @"D:\视频\海边.mp4";
    private static readonly DateTime Modified = new(2026, 11, 15, 8, 0, 0, DateTimeKind.Utc);

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void 同一个视频_每次算出的路径都一样_在缓存目录下_扩展名jpg()
    {
        var first = VideoFrameCache.PathFor(_directory, Video, Modified, 1000);
        var second = VideoFrameCache.PathFor(_directory, Video, Modified, 1000);

        Assert.Equal(first, second);
        Assert.Equal(_directory, Path.GetDirectoryName(first));
        Assert.Equal(".jpg", Path.GetExtension(first));
    }

    [Fact]
    public void 路径只是大小写不同_算同一个视频()
    {
        Assert.Equal(
            VideoFrameCache.PathFor(_directory, Video, Modified, 1000),
            VideoFrameCache.PathFor(_directory, @"d:\视频\海边.MP4", Modified, 1000));
    }

    [Fact]
    public void 视频被替换_修改时间或大小变了_路径不同()
    {
        var original = VideoFrameCache.PathFor(_directory, Video, Modified, 1000);

        Assert.NotEqual(original, VideoFrameCache.PathFor(_directory, Video, Modified.AddMinutes(1), 1000));
        Assert.NotEqual(original, VideoFrameCache.PathFor(_directory, Video, Modified, 2000));
    }

    [Fact]
    public void 清理时只保留当前视频的第一帧()
    {
        Directory.CreateDirectory(_directory);
        var old = Path.Combine(_directory, "old.jpg");
        var current = Path.Combine(_directory, "current.jpg");
        File.WriteAllText(old, "旧");
        File.WriteAllText(current, "新");

        VideoFrameCache.DeleteAllExcept(_directory, current);

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(current));
    }

    [Fact]
    public void 目录不存在时清理_不报错()
    {
        VideoFrameCache.DeleteAllExcept(_directory, Path.Combine(_directory, "current.jpg"));
    }
}