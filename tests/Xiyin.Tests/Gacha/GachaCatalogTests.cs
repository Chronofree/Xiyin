using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaCatalogTests : IDisposable
{
    private const string Valid = """
        {"version":1,
         "pools":[{"type":1,"name":"角色活动唤取","fiveStarPity":80,"fourStarPity":10,"fiftyFifty":true},
                  {"type":5,"name":"新手唤取","fiveStarPity":50,"fourStarPity":10,"fiftyFifty":false}],
         "standardFiveStars":["1104","1203"]}
        """;

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    public GachaCatalogTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void 内置数据文件_13种卡池和15个常驻五星()
    {
        var catalog = GachaCatalogProvider.LoadBuiltIn();

        Assert.Equal(Enumerable.Range(1, 13), catalog.Pools.Select(p => p.Type));
        Assert.Equal(15, catalog.StandardFiveStars.Count);
        Assert.Contains("1203", catalog.StandardFiveStars);
    }

    [Fact]
    public void 内置数据文件_规则()
    {
        var catalog = GachaCatalogProvider.LoadBuiltIn();

        Assert.Equal("角色活动唤取", catalog.Find(1).Name);
        Assert.True(catalog.Find(1).FiftyFifty);
        Assert.False(catalog.Find(2).FiftyFifty);
        Assert.Equal(50, catalog.Find(5).FiveStarPity);
        Assert.Equal("角色联动唤取", catalog.Find(10).Name);
        Assert.All(catalog.Pools, p => Assert.Equal(10, p.FourStarPity));
    }

    [Fact]
    public void 内置数据文件_新手卡池是5_6_7()
    {
        var catalog = GachaCatalogProvider.LoadBuiltIn();

        Assert.Equal(new[] { 5, 6, 7 }, catalog.Pools.Where(p => p.Beginner).Select(p => p.Type));
    }

    [Fact]
    public void 名称太长的卡池有简写_其他显示原名()
    {
        var catalog = GachaCatalogProvider.LoadBuiltIn();

        Assert.Equal("感恩定向唤取", catalog.Find(7).DisplayName);
        Assert.Equal("新手自选唤取（感恩定向唤取）", catalog.Find(7).Name);
        Assert.Equal("新手自选唤取", catalog.Find(6).DisplayName);
        Assert.Equal("卡池 14", catalog.Find(14).DisplayName);
    }

    [Fact]
    public void 解析_没写beginner时不是新手卡池_写了按它()
    {
        var catalog = GachaCatalogParser.Parse("""
            {"pools":[{"type":1,"name":"a","fiveStarPity":80,"fourStarPity":10,"fiftyFifty":true},
                      {"type":5,"name":"b","fiveStarPity":50,"fourStarPity":10,"fiftyFifty":false,"beginner":true}],
             "standardFiveStars":[]}
            """)!;

        Assert.False(catalog.Find(1).Beginner);
        Assert.True(catalog.Find(5).Beginner);
    }

    [Fact]
    public void 解析_按类型排序()
    {
        var catalog = GachaCatalogParser.Parse(Valid);

        Assert.NotNull(catalog);
        Assert.Equal(new[] { 1, 5 }, catalog.Pools.Select(p => p.Type));
        Assert.Equal(50, catalog.Find(5).FiveStarPity);
    }

    [Fact]
    public void 数据文件里没有的类型_按默认规则()
    {
        var pool = GachaCatalogParser.Parse(Valid)!.Find(14);

        Assert.Equal("卡池 14", pool.Name);
        Assert.Equal(80, pool.FiveStarPity);
        Assert.False(pool.FiftyFifty);
    }

    [Theory]
    [InlineData("不是 JSON")]
    [InlineData("""{"pools":[]}""")]
    [InlineData("""{"pools":[],"standardFiveStars":[]}""")]
    [InlineData("""{"pools":[{"type":1,"name":"a","fiveStarPity":80,"fourStarPity":10,"fiftyFifty":true},{"type":1,"name":"b","fiveStarPity":80,"fourStarPity":10,"fiftyFifty":true}],"standardFiveStars":[]}""")]
    [InlineData("""{"pools":[{"type":1,"name":"","fiveStarPity":80,"fourStarPity":10,"fiftyFifty":true}],"standardFiveStars":[]}""")]
    [InlineData("""{"pools":[{"type":1,"name":"a","fiveStarPity":0,"fourStarPity":10,"fiftyFifty":true}],"standardFiveStars":[]}""")]
    [InlineData("""{"pools":[{"type":1,"name":"a","fiveStarPity":80,"fourStarPity":10,"fiftyFifty":"yes"}],"standardFiveStars":[]}""")]
    [InlineData("""{"pools":[{"type":1,"name":"a","fiveStarPity":80,"fourStarPity":10,"fiftyFifty":true}],"standardFiveStars":[1104]}""")]
    [InlineData("""{"pools":[{"type":1,"name":"a","fiveStarPity":80,"fourStarPity":10,"fiftyFifty":true,"beginner":"yes"}],"standardFiveStars":[]}""")]
    [InlineData("""{"pools":[{"type":1,"name":"a","fiveStarPity":80,"fourStarPity":10,"fiftyFifty":true,"shortName":""}],"standardFiveStars":[]}""")]
    public void 格式不对_返回null(string json)
    {
        Assert.Null(GachaCatalogParser.Parse(json));
    }

    [Fact]
    public void 数据目录没有文件_用内置的()
    {
        var provider = new GachaCatalogProvider(Path.Combine(_root, "pools.json"));

        Assert.Equal(13, provider.Catalog.Pools.Count);
        Assert.False(provider.OverrideInvalid);
    }

    [Fact]
    public void 数据目录有文件_优先用它()
    {
        var path = Path.Combine(_root, "pools.json");
        File.WriteAllText(path, Valid);

        var provider = new GachaCatalogProvider(path);

        Assert.Equal(2, provider.Catalog.Pools.Count);
        Assert.False(provider.OverrideInvalid);
    }

    [Fact]
    public void 数据目录的文件格式不对_退回内置的并标记()
    {
        var path = Path.Combine(_root, "pools.json");
        File.WriteAllText(path, "{ 写错了 ");

        var provider = new GachaCatalogProvider(path);

        Assert.Equal(13, provider.Catalog.Pools.Count);
        Assert.True(provider.OverrideInvalid);
    }
}