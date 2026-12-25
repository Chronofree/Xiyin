using System.Net;
using Xiyin.Core.Community;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class CommunityImageCacheTests : IDisposable
{
    private const string Icon = "https://example.com/goods/star.png";
    private const string Missing = "https://example.com/goods/missing.png";

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly FakeHttpHandler _http = new(new Dictionary<string, (HttpStatusCode Status, string Body)>
    {
        [Icon] = (HttpStatusCode.OK, "png-bytes"),
    });

    private readonly CommunityImageCache _cache;

    public CommunityImageCacheTests() => _cache = new CommunityImageCache(new HttpClient(_http), _root, TimeSpan.Zero);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void 文件名_同一地址相同_保留常见扩展名()
    {
        Assert.Equal(CommunityImageCache.FileName(Icon), CommunityImageCache.FileName(Icon));
        Assert.NotEqual(CommunityImageCache.FileName(Icon), CommunityImageCache.FileName(Missing));
        Assert.EndsWith(".png", CommunityImageCache.FileName(Icon));
        Assert.EndsWith(".img", CommunityImageCache.FileName("https://example.com/a?x=1"));
        Assert.Equal(20, CommunityImageCache.FileName(Icon).Length);
    }

    [Fact]
    public void 只支持https()
    {
        Assert.True(CommunityImageCache.IsSupported(Icon));
        Assert.False(CommunityImageCache.IsSupported("http://example.com/a.png"));
        Assert.False(CommunityImageCache.IsSupported(""));
    }

    [Fact]
    public async Task 第一次下载_之后从缓存读()
    {
        var path = await _cache.GetAsync(Icon);

        Assert.NotNull(path);
        Assert.Equal("png-bytes", await File.ReadAllTextAsync(path!));
        Assert.Equal(path, await _cache.GetAsync(Icon));
        Assert.Single(_http.RequestedUrls);
    }

    [Fact]
    public async Task 从缓存读时_更新使用时间()
    {
        var now = new DateTimeOffset(2026, 12, 25, 4, 0, 0, TimeSpan.Zero);
        var cache = new CommunityImageCache(new HttpClient(_http), _root, TimeSpan.Zero, new ManualTimeProvider(now));
        var path = await cache.GetAsync(Icon);
        Assert.NotNull(path);
        File.SetLastWriteTimeUtc(path!, now.UtcDateTime.AddDays(-20));

        await cache.GetAsync(Icon);

        Assert.Equal(now.UtcDateTime, File.GetLastWriteTimeUtc(path!));
    }

    [Fact]
    public async Task 下载失败_重试一次后返回null_不留文件()
    {
        Assert.Null(await _cache.GetAsync(Missing));
        Assert.Equal(2, _http.RequestedUrls.Count);
        Assert.False(Directory.Exists(_root) && Directory.EnumerateFiles(_root).Any());
    }

    [Fact]
    public async Task 第一次失败_重试成功()
    {
        var http = new FakeHttpHandler(new Dictionary<string, (HttpStatusCode Status, string Body)>
        {
            [Icon] = (HttpStatusCode.OK, "png-bytes"),
        })
        {
            FailFirst = 1,
        };
        var cache = new CommunityImageCache(new HttpClient(http), _root, TimeSpan.Zero);

        Assert.NotNull(await cache.GetAsync(Icon));
        Assert.Equal(2, http.RequestedUrls.Count);
    }

    [Fact]
    public async Task 同一地址同时请求_只下载一次()
    {
        var paths = await Task.WhenAll(_cache.GetAsync(Icon), _cache.GetAsync(Icon), _cache.GetAsync(Icon));

        Assert.All(paths, p => Assert.NotNull(p));
        Assert.Single(_http.RequestedUrls);
    }

    [Fact]
    public async Task 不支持的地址_不发请求()
    {
        Assert.Null(await _cache.GetAsync("http://example.com/a.png"));
        Assert.Empty(_http.RequestedUrls);
    }
}
