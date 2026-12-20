using System.Net;
using Xiyin.Core.Wallpaper;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Wallpaper;

public sealed class WallpaperCacheTests : IDisposable
{
    private const string ImageUrl = "https://example.com/a/first.webp";
    private const string OldUrl = "https://example.com/a/old.webp";

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private (WallpaperCache Cache, FakeHttpHandler Handler) Create(HttpStatusCode status = HttpStatusCode.OK)
    {
        var handler = new FakeHttpHandler(new()
        {
            [ImageUrl] = (status, "图片内容"),
            [OldUrl] = (HttpStatusCode.OK, "旧图片"),
        });
        return (new WallpaperCache(new HttpClient(handler), _directory), handler);
    }

    [Fact]
    public async Task 第一次下载_保存到本地_扩展名保留()
    {
        var (cache, _) = Create();

        var path = await cache.GetOrDownloadAsync(ImageUrl);

        Assert.NotNull(path);
        Assert.True(File.Exists(path));
        Assert.Equal(".webp", Path.GetExtension(path));
        Assert.Equal("图片内容", File.ReadAllText(path));
    }

    [Fact]
    public async Task 已经下载过_不再发请求()
    {
        var (cache, handler) = Create();
        await cache.GetOrDownloadAsync(ImageUrl);

        var path = await cache.GetOrDownloadAsync(ImageUrl);

        Assert.NotNull(path);
        Assert.Single(handler.RequestedUrls);
    }

    [Fact]
    public async Task 下载失败_返回null_不留下半个文件()
    {
        var (cache, _) = Create(HttpStatusCode.InternalServerError);

        Assert.Null(await cache.GetOrDownloadAsync(ImageUrl));
        Assert.Empty(Directory.GetFiles(_directory));
    }

    [Fact]
    public async Task 没下载过时_TryGetCached返回null()
    {
        var (cache, handler) = Create();

        Assert.Null(cache.TryGetCached(ImageUrl));
        Assert.Empty(handler.RequestedUrls);

        await cache.GetOrDownloadAsync(ImageUrl);
        Assert.NotNull(cache.TryGetCached(ImageUrl));
    }

    [Fact]
    public async Task 清理时只保留当前用到的文件()
    {
        var (cache, _) = Create();
        var old = await cache.GetOrDownloadAsync(OldUrl);
        var current = await cache.GetOrDownloadAsync(ImageUrl);

        cache.DeleteAllExcept(ImageUrl);

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(current));
    }

    [Fact]
    public async Task 子文件夹_和上层的清理互不影响()
    {
        var (cache, _) = Create();
        var slogan = await cache.Subfolder("slogan").GetOrDownloadAsync(OldUrl);

        cache.DeleteAllExcept(ImageUrl);

        Assert.NotNull(slogan);
        Assert.True(File.Exists(slogan));
        Assert.Equal(Path.Combine(_directory, "slogan"), Path.GetDirectoryName(slogan));
    }

    [Fact]
    public async Task 找最新的文件()
    {
        var (cache, _) = Create();
        Assert.Null(cache.FindLatest());

        var old = await cache.GetOrDownloadAsync(OldUrl);
        var current = await cache.GetOrDownloadAsync(ImageUrl);
        File.SetLastWriteTimeUtc(old!, DateTime.UtcNow.AddHours(-1));

        Assert.Equal(current, cache.FindLatest());
    }
}