using System.Net;
using Xiyin.Core.Wallpaper;
using Xiyin.Tests.Fakes;
using System.IO.Compression;
using System.Text;

namespace Xiyin.Tests.Wallpaper;

public sealed class OfficialWallpaperTests
{
    private const string Key = "5b3a2442a9fb4927a531069f602d304b";
    private const string VideoUrl = "https://pcdownload-huoshan.aki-game.com/launcher/game/10003/G152/official/assets/background/20261106/f24920c847b24826a5fceee638508897.mp4";
    private const string ImageUrl = "https://pcdownload-huoshan.aki-game.com/launcher/game/10003/G152/official/assets/background/20261106/a2263e6a30534a33a841a3ba52d3474f.webp";
    private const string SloganUrl = "https://pcdownload-huoshan.aki-game.com/launcher/game/10003/G152/official/assets/background/20261106/3e01d8ae43a545e88337ffa7a281302d.png";

    private const string IndexJson = $$$"""
        {"cdnList":[],"resourcePacks":[],"bundles":{},"config":{"keyFileCheckSwitch":1,"functionCode":{"background":"{{{Key}}}"}},"resourcesGray":null,"predownload":null}
        """;

    private const string BackgroundJson = $$"""
        {"functionSwitch":1,"backgroundFile":"{{VideoUrl}}","backgroundFileType":2,"firstFrameImage":"{{ImageUrl}}","slogan":"{{SloganUrl}}"}
        """;

    private static readonly string IndexUrl = $"{OfficialWallpaperSource.BaseUrl}/index.json";
    private static readonly string BackgroundUrl = $"{OfficialWallpaperSource.BaseUrl}/background/{Key}/zh-Hans.json";

    [Fact]
    public void 从indexjson读出背景配置编号()
    {
        Assert.Equal(Key, OfficialWallpaperParser.ParseBackgroundKey(IndexJson));
    }

    [Fact]
    public void gzip压缩的返回内容_先解压再读()
    {
        // 模拟官方 CDN：把 JSON 用 gzip 压缩后返回
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionMode.Compress))
        {
            gzip.Write(Encoding.UTF8.GetBytes(IndexJson));
        }

        var text = OfficialWallpaperParser.DecodeText(output.ToArray());

        Assert.Equal(Key, OfficialWallpaperParser.ParseBackgroundKey(text));
    }

    [Fact]
    public void 没压缩的返回内容_原样读出()
    {
        Assert.Equal(IndexJson, OfficialWallpaperParser.DecodeText(Encoding.UTF8.GetBytes(IndexJson)));
    }

    [Theory]
    [InlineData("""{"config":{}}""")]
    [InlineData("""{"config":{"functionCode":{"background":""}}}""")]
    [InlineData("""{"functionCode":{"background":"abc"}}""")]   // 位置不对，不在 config 下面
    [InlineData("不是 JSON")]
    public void indexjson里没有背景编号_返回null(string json)
    {
        Assert.Null(OfficialWallpaperParser.ParseBackgroundKey(json));
    }

    [Fact]
    public void 背景配置_读出视频_第一帧图片和标题图()
    {
        var wallpaper = OfficialWallpaperParser.ParseBackground(Key, BackgroundJson);

        Assert.Equal(new OfficialWallpaper(Key, VideoUrl, ImageUrl, SloganUrl), wallpaper);
    }

    [Fact]
    public void 没有标题图_其他照常()
    {
        var json = BackgroundJson.Replace($",\"slogan\":\"{SloganUrl}\"", "");

        Assert.Equal(new OfficialWallpaper(Key, VideoUrl, ImageUrl), OfficialWallpaperParser.ParseBackground(Key, json));
    }

    [Fact]
    public void 标题图地址不是https_只丢掉标题图()
    {
        var json = BackgroundJson.Replace(SloganUrl, SloganUrl.Replace("https://", "http://"));

        Assert.Equal(new OfficialWallpaper(Key, VideoUrl, ImageUrl), OfficialWallpaperParser.ParseBackground(Key, json));
    }

    [Fact]
    public void 官方关掉了背景_返回null()
    {
        var json = BackgroundJson.Replace("\"functionSwitch\":1", "\"functionSwitch\":0");

        Assert.Null(OfficialWallpaperParser.ParseBackground(Key, json));
    }

    [Fact]
    public void 地址不是https_不采用()
    {
        var json = BackgroundJson.Replace("https://", "http://");

        Assert.Null(OfficialWallpaperParser.ParseBackground(Key, json));
    }

    [Fact]
    public async Task 正常情况_依次请求两个地址并返回壁纸()
    {
        var handler = new FakeHttpHandler(new()
        {
            [IndexUrl] = (HttpStatusCode.OK, IndexJson),
            [BackgroundUrl] = (HttpStatusCode.OK, BackgroundJson),
        });
        var source = new OfficialWallpaperSource(new HttpClient(handler));

        var wallpaper = await source.GetCurrentAsync();

        Assert.Equal(new OfficialWallpaper(Key, VideoUrl, ImageUrl, SloganUrl), wallpaper);
        Assert.Equal(new[] { IndexUrl, BackgroundUrl }, handler.RequestedUrls);
    }

    [Fact]
    public async Task 网络请求失败_返回null而不是抛异常()
    {
        var source = new OfficialWallpaperSource(new HttpClient(new FakeHttpHandler(new())));

        Assert.Null(await source.GetCurrentAsync());
    }

    [Fact]
    public async Task 第一次请求失败_自动重试后成功()
    {
        var handler = new FakeHttpHandler(new()
        {
            [IndexUrl] = (HttpStatusCode.OK, IndexJson),
            [BackgroundUrl] = (HttpStatusCode.OK, BackgroundJson),
        })
        {
            FailFirst = 1, // 第一次请求返回 503
        };
        var source = new OfficialWallpaperSource(new HttpClient(handler));

        var wallpaper = await source.GetCurrentAsync();

        Assert.Equal(new OfficialWallpaper(Key, VideoUrl, ImageUrl, SloganUrl), wallpaper);
        Assert.Equal(new[] { IndexUrl, IndexUrl, BackgroundUrl }, handler.RequestedUrls); // index.json 请求了两次
    }
}