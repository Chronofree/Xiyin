using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaLinkParserTests
{
    [Fact]
    public void JSON行_取出全部参数()
    {
        var link = GachaLinkParser.FindLast(GameLogSamples.JsonLine(GameLogSamples.Link()));

        Assert.NotNull(link);
        Assert.Equal(GameLogSamples.Link(), link.Url);
        Assert.Equal("100000001", link.PlayerId);
        Assert.Equal("rec0001", link.RecordId);
        Assert.Equal("pool0001", link.ResourcesId);
        Assert.Equal("svr0001", link.ServerId);
        Assert.Equal("zh-Hans", link.Language);
        Assert.Equal("100001", link.GachaId);
        Assert.Equal("2", link.GachaType);
        Assert.Equal("cn", link.ServerArea);
    }

    [Fact]
    public void url等号行_在空格处截断()
    {
        var link = GachaLinkParser.FindLast(GameLogSamples.UrlLine(GameLogSamples.Link()));

        Assert.Equal(GameLogSamples.Link(), link?.Url);
    }

    [Fact]
    public void 多个链接_取最后一个()
    {
        var text = string.Join("\n",
            GameLogSamples.JsonLine(GameLogSamples.Link("old")),
            "[GameThread]LogTemp: 其他内容",
            GameLogSamples.UrlLine(GameLogSamples.Link("new")));

        Assert.Equal("new", GachaLinkParser.FindLast(text)?.RecordId);
    }

    [Fact]
    public void 转义的and符号_还原()
    {
        var link = GachaLinkParser.FindLast(GameLogSamples.JsonLine(GameLogSamples.Link(separator: "\\u0026")));

        Assert.Equal(GameLogSamples.Link(), link?.Url);
        Assert.Equal("rec0001", link?.RecordId);
    }

    [Fact]
    public void 链接后面跟着反斜杠和引号_去掉反斜杠()
    {
        var link = GachaLinkParser.FindLast("{\\\"url\\\":\\\"" + GameLogSamples.Link() + "\\\"}");

        Assert.Equal(GameLogSamples.Link(), link?.Url);
    }

    [Fact]
    public void 最后一个缺少参数_退回上一个完整的()
    {
        var text = GameLogSamples.JsonLine(GameLogSamples.Link("good")) + "\n"
            + GameLogSamples.JsonLine(GameLogSamples.Host + "?svr_id=svr0001&player_id=100000001&lang=zh-Hans");

        Assert.Equal("good", GachaLinkParser.FindLast(text)?.RecordId);
    }

    [Fact]
    public void 没有链接_返回null()
    {
        Assert.Null(GachaLinkParser.FindLast("[GameThread]LogExit: Exiting.\nLog file closed"));
    }

    [Fact]
    public void 国际服链接_不认()
    {
        var oversea = GameLogSamples.Link().Replace(
            "aki-gm-resources.aki-game.com", "aki-gm-resources-oversea.aki-game.net");

        Assert.Null(GachaLinkParser.FindLast(GameLogSamples.JsonLine(oversea)));
    }

    [Theory]
    [InlineData("player_id")]
    [InlineData("record_id")]
    [InlineData("resources_id")]
    [InlineData("svr_id")]
    [InlineData("lang")]
    public void 缺少必需参数_返回null(string key)
    {
        var url = GameLogSamples.Link().Replace(key + "=", "x_" + key + "=");

        Assert.Null(GachaLinkParser.Parse(url));
    }

    [Fact]
    public void 可选参数缺少_仍然有效()
    {
        var url = GameLogSamples.Host
            + "?svr_id=svr0001&player_id=100000001&lang=zh-Hans&record_id=rec0001&resources_id=pool0001";

        var link = GachaLinkParser.Parse(url);

        Assert.NotNull(link);
        Assert.Null(link.GachaId);
        Assert.Null(link.GachaType);
        Assert.Null(link.ServerArea);
    }

    [Fact]
    public void 参数值是百分号编码_解码()
    {
        var url = GameLogSamples.Link().Replace("lang=zh-Hans", "lang=zh%2DHans");

        Assert.Equal("zh-Hans", GachaLinkParser.Parse(url)?.Language);
    }
}