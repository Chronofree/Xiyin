using Xiyin.Core.Screenshot;
using static Xiyin.Tests.Screenshot.ScreenshotSamples;

namespace Xiyin.Tests.Screenshot;

public sealed class ThumbnailCacheTests : IDisposable
{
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
    public void 同一张截图_路径固定_在缓存目录下_扩展名jpg()
    {
        var item = At(2026, 10, 5, 17, 12);

        var first = ThumbnailCache.PathFor(_directory, item);

        Assert.Equal(first, ThumbnailCache.PathFor(_directory, item));
        Assert.Equal(_directory, Path.GetDirectoryName(first));
        Assert.Equal(".jpg", Path.GetExtension(first));
        Assert.True(ThumbnailCache.IsCacheFile(first));
    }

    [Fact]
    public void 路径只是大小写不同_算同一张()
    {
        var item = At(2026, 10, 5, 17, 12);
        var upper = item with { FilePath = item.FilePath.ToUpperInvariant() };

        Assert.Equal(ThumbnailCache.PathFor(_directory, item), ThumbnailCache.PathFor(_directory, upper));
    }

    [Fact]
    public void 原图变了_修改时间或大小不同_路径不同()
    {
        var item = At(2026, 10, 5, 17, 12);
        var original = ThumbnailCache.PathFor(_directory, item);

        Assert.NotEqual(original, ThumbnailCache.PathFor(_directory, item with { LastWriteUtc = item.LastWriteUtc.AddSeconds(1) }));
        Assert.NotEqual(original, ThumbnailCache.PathFor(_directory, item with { Length = 200 }));
    }

    [Fact]
    public void 清理_只删原图已不在的缩略图_其他文件不碰()
    {
        Directory.CreateDirectory(_directory);
        var item = At(2026, 10, 5, 17, 12);
        var keep = ThumbnailCache.PathFor(_directory, item);
        var stale = Path.Combine(_directory, "0123456789abcdef.jpg");
        var screenshot = Path.Combine(_directory, "20261005171209.png");
        var note = Path.Combine(_directory, "note.txt");
        foreach (var file in new[] { keep, stale, screenshot, note })
        {
            File.WriteAllText(file, "x");
        }

        var deleted = ThumbnailCache.DeleteStale(_directory, new[] { item });

        Assert.Equal(1, deleted);
        Assert.False(File.Exists(stale));
        Assert.True(File.Exists(keep));
        Assert.True(File.Exists(screenshot));
        Assert.True(File.Exists(note));
    }

    [Fact]
    public void 缓存目录不存在时清理_不报错()
    {
        Assert.Equal(0, ThumbnailCache.DeleteStale(_directory, Array.Empty<ScreenshotItem>()));
    }
}