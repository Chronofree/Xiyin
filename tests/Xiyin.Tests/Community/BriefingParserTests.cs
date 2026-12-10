using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class BriefingParserTests
{
    [Fact]
    public void 期数_每种从新到旧()
    {
        var periods = BriefingParser.ReadPeriods(BriefingSamples.Periods)!;

        Assert.Equal(new[] { 202647, 202646, 202645, 202644 }, periods[BriefingKind.Week].Select(p => p.Index));
        Assert.Equal("11月16日~11月22日", periods[BriefingKind.Week][0].Title);
        Assert.Equal(new[] { 202611, 202610, 202609 }, periods[BriefingKind.Month].Select(p => p.Index));
        Assert.Equal(new[] { "3.8版本", "3.7版本" }, periods[BriefingKind.Version].Select(p => p.Title));
    }

    [Fact]
    public void 期数_缺某一种时为空列表()
    {
        var periods = BriefingParser.ReadPeriods("""{"weeks":[{"title":"x","index":"202647"}]}""")!;

        Assert.Equal(202647, Assert.Single(periods[BriefingKind.Week]).Index);
        Assert.Empty(periods[BriefingKind.Month]);
        Assert.Empty(periods[BriefingKind.Version]);
    }

    [Fact]
    public void 明细_四种资源_来源按顺序()
    {
        var data = BriefingParser.Read(BriefingSamples.Month)!;

        Assert.Equal(new[] { 1, 2, 3, 4 }, data.Resources.Select(r => r.Type));
        var coin = data.Resources[0];
        Assert.Equal(4358986L, coin.Total);
        Assert.Equal("11%", coin.Increase);
        Assert.Equal(new[] { "日常挑战", "其他" }, coin.Sources.Select(s => s.Name));
        Assert.Equal(1928000L, coin.Sources[0].Count);
        Assert.Equal("", data.Resources[3].Increase);
        Assert.Empty(data.Resources[3].Sources);
    }

    [Fact]
    public void 明细_没有itemList时用旧字段()
    {
        var data = BriefingParser.Read(BriefingSamples.Legacy)!;

        Assert.Equal(new[] { 1, 2 }, data.Resources.Select(r => r.Type));
        Assert.Equal("", data.Resources[0].Increase);
        Assert.Equal("5%", data.Resources[1].Increase);
        Assert.Equal(240L, Assert.Single(data.Resources[1].Sources).Count);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{")]
    public void 明细_没有内容或不对_返回null(string json)
    {
        Assert.Null(BriefingParser.Read(json));
    }

    [Fact]
    public void 资源名称和顺序()
    {
        Assert.Equal(new[] { 2, 4, 3, 1 }, BriefingResources.All.Select(r => r.Type));
        Assert.Equal("唤声涡纹", BriefingResources.Find(3)!.Name);
        Assert.Equal("浮金波纹 · 铸潮波纹", BriefingResources.Find(4)!.Name);
        Assert.Null(BriefingResources.Find(9));
        Assert.All(BriefingResources.All, r => Assert.StartsWith("https://", r.IconUrl));
    }
}
