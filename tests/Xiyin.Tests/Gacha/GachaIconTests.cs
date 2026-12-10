using System.Net;
using Xiyin.Core.Gacha;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Gacha;

public sealed class GachaIconTests : IDisposable
{
    private const string ChunUrl = "https://example.com/c/chun.png";
    private const string BladeUrl = "https://example.com/w/blade.png";

    private static readonly string Characters = Catalogue(("椿", ChunUrl));
    private static readonly string Weapons = Catalogue(("浩境粼光", BladeUrl));

    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero));

    private string IndexPath => Path.Combine(_root, "gacha-icons.json");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void 解析图鉴_取名称和图片地址_不完整的跳过()
    {
        var json = """
            {"code":200,"data":{"results":{"records":[
            {"name":"椿","content":{"contentUrl":"https://example.com/c/chun.png"}},
            {"name":"","content":{"contentUrl":"https://example.com/c/empty.png"}},
            {"name":"今汐","content":{"contentUrl":"http://example.com/c/jinhsi.png"}},
            {"name":"长离","content":{}}
            ]}}}
            """;

        var map = GachaIconParser.ParseCatalogue(json);

        Assert.NotNull(map);
        Assert.Equal(ChunUrl, Assert.Single(map).Value);
    }

    [Theory]
    [InlineData("不是 JSON")]
    [InlineData("""{"code":500,"data":null}""")]
    [InlineData("""{"code":200,"data":{"results":{"records":[]}}}""")]
    public void 解析图鉴_格式不对或没有内容_返回null(string json)
    {
        Assert.Null(GachaIconParser.ParseCatalogue(json));
    }

    [Fact]
    public void 索引写入后读回_内容不变()
    {
        var index = new GachaIconIndex(
            new Dictionary<string, string> { ["椿"] = ChunUrl },
            new Dictionary<string, string> { ["浩境粼光"] = BladeUrl },
            _time.Now);

        var again = GachaIconParser.ParseIndex(GachaIconParser.WriteIndex(index));

        Assert.NotNull(again);
        Assert.Equal(ChunUrl, again.Characters["椿"]);
        Assert.Equal(BladeUrl, again.Weapons["浩境粼光"]);
        Assert.Equal(_time.Now, again.UpdatedAt);
        Assert.Null(GachaIconParser.ParseIndex("{}"));
    }

    [Fact]
    public void 按类型查找_角色是竖图_武器是方图()
    {
        var index = new GachaIconIndex(
            new Dictionary<string, string> { ["椿"] = ChunUrl },
            new Dictionary<string, string> { ["浩境粼光"] = BladeUrl },
            _time.Now);

        Assert.Equal(new GachaIcon(ChunUrl, GachaIconShape.Portrait), index.Find("椿", "角色"));
        Assert.Equal(new GachaIcon(BladeUrl, GachaIconShape.Square), index.Find("浩境粼光", "武器"));
        Assert.Null(index.Find("椿", "武器"));
        Assert.Null(index.Find("椿", "其他"));
    }

    [Fact]
    public async Task 没有索引_获取图鉴并保存()
    {
        var handler = new CatalogueHandler(Characters, Weapons);
        var source = new GachaIconSource(new HttpClient(handler), IndexPath, _time);

        var icon = await source.FindAsync("椿", "角色");

        Assert.Equal(ChunUrl, icon?.Url);
        Assert.Equal(new[] { "1105", "1106" }, handler.Catalogues);
        Assert.Contains("9", handler.WikiTypes);
        Assert.True(File.Exists(IndexPath));
    }

    [Fact]
    public async Task 索引是新的_直接用不发请求()
    {
        await new GachaIconSource(new HttpClient(new CatalogueHandler(Characters, Weapons)), IndexPath, _time).FindAsync("椿", "角色");
        var handler = new CatalogueHandler(Characters, Weapons);
        var source = new GachaIconSource(new HttpClient(handler), IndexPath, _time);

        Assert.Equal(BladeUrl, (await source.FindAsync("浩境粼光", "武器"))?.Url);
        Assert.Empty(handler.Catalogues);
    }

    [Fact]
    public async Task 找不到名称_重新获取_每次运行只获取一次()
    {
        var handler = new CatalogueHandler(Characters, Weapons);
        var source = new GachaIconSource(new HttpClient(handler), IndexPath, _time);
        await source.FindAsync("椿", "角色");

        Assert.Null(await source.FindAsync("新角色", "角色"));
        Assert.Null(await source.FindAsync("另一个新角色", "角色"));
        Assert.Equal(2, handler.Catalogues.Count);
    }

    [Fact]
    public async Task 索引超过7天_重新获取()
    {
        await new GachaIconSource(new HttpClient(new CatalogueHandler(Characters, Weapons)), IndexPath, _time).FindAsync("椿", "角色");
        _time.Now = _time.Now.AddDays(8);
        var handler = new CatalogueHandler(Characters, Weapons);
        var source = new GachaIconSource(new HttpClient(handler), IndexPath, _time);

        Assert.Equal(ChunUrl, (await source.FindAsync("椿", "角色"))?.Url);
        Assert.Equal(2, handler.Catalogues.Count);
    }

    [Fact]
    public async Task 网络失败_返回null_不保存()
    {
        var handler = new CatalogueHandler(null, null);
        var source = new GachaIconSource(new HttpClient(handler), IndexPath, _time);

        Assert.Null(await source.FindAsync("椿", "角色"));
        Assert.False(File.Exists(IndexPath));
    }

    [Fact]
    public async Task 不是角色或武器_不发请求()
    {
        var handler = new CatalogueHandler(Characters, Weapons);
        var source = new GachaIconSource(new HttpClient(handler), IndexPath, _time);

        Assert.Null(await source.FindAsync("椿", "道具"));
        Assert.Empty(handler.Catalogues);
    }

    private static string Catalogue(params (string Name, string Url)[] items) =>
        "{\"code\":200,\"data\":{\"results\":{\"records\":["
        + string.Join(",", items.Select(i => "{\"name\":\"" + i.Name + "\",\"content\":{\"contentUrl\":\"" + i.Url + "\"}}"))
        + "]}}}";

    // 按表单里的 catalogueId 返回对应目录；没准备内容时返回 503
    private sealed class CatalogueHandler(string? characters, string? weapons) : HttpMessageHandler
    {
        public List<string> Catalogues { get; } = [];

        public List<string> WikiTypes { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var form = await request.Content!.ReadAsStringAsync(cancellationToken);
            var id = form.Split('&').Select(p => p.Split('=')).First(p => p[0] == "catalogueId")[1];
            Catalogues.Add(id);
            WikiTypes.AddRange(request.Headers.GetValues("wiki_type"));
            var body = id == "1105" ? characters : weapons;
            return body is null
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        }
    }
}
