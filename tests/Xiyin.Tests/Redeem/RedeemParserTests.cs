using Xiyin.Core.Redeem;

namespace Xiyin.Tests.Redeem;

public sealed class RedeemParserTests
{
    [Theory]
    [InlineData("《鸣潮》3.8版本前瞻通讯将于2026年11月6日19:00正式播出", 11, 6)]
    [InlineData("《鸣潮》3.7版本前瞻通讯将于2026年9月19日19:00正式播出", 9, 19)]
    [InlineData("4.0版本前瞻通讯将于2026年12月11日19：00正式播出", 12, 11)]
    public void 预告里的开播时间(string text, int month, int day) =>
        Assert.Equal(RedeemSamples.Time(month, day, 19), RedeemParser.ReadStart(text));

    [Theory]
    [InlineData(RedeemSamples.Review40)]
    [InlineData("前瞻通讯将于2026年13月1日19:00正式播出")]
    [InlineData("前瞻通讯将于近期播出")]
    public void 没有时间或时间不对_返回空(string text) => Assert.Null(RedeemParser.ReadStart(text));

    [Theory]
    [InlineData("2026年12月14日00:00", 12, 14, 0, 0)]
    [InlineData("2026年11月8日23:59", 11, 8, 23, 59)]
    [InlineData("2026年11月8日24:00", 11, 9, 0, 0)]
    public void 官方文字_兑换码和有效期(string time, int month, int day, int hour, int minute)
    {
        var codes = Official($"版本前瞻通讯兑换码：【TESTCODEA】、【TESTCODEB】请查收，兑换码有效期至{time}");

        Assert.NotNull(codes);
        Assert.Equal(["TESTCODEA", "TESTCODEB"], codes.Codes);
        Assert.Equal(RedeemSamples.Time(month, day, hour, minute), codes.ExpiresAt);
        Assert.True(codes.IsOfficial);
        Assert.False(codes.IsEstimated);
    }

    [Fact]
    public void 官方文字没写有效期_按前瞻加两天推算()
    {
        var codes = Official("兑换码：【TESTCODEA】");

        Assert.Equal(RedeemSamples.Time(12, 13, 23, 59), codes?.ExpiresAt);
        Assert.True(codes?.IsEstimated);
    }

    [Fact]
    public void 官方文字_只认官方账号()
    {
        Assert.Null(RedeemParser.ReadOfficialCodes(
            [new RedeemComment("100000001", RedeemSamples.Official40)], RedeemSamples.Time(12, 11, 20, 40)));
        Assert.Null(Official("感谢各位漂泊者的观看"));
    }

    [Fact]
    public void 搜索结果_只留官方的_去掉标记()
    {
        var json = RedeemSamples.Posts(
            "postList",
            RedeemSamples.Post("1", RedeemSamples.Preview40, RedeemSamples.Time(12, 4, 11)),
            ("2", "4.0前瞻通讯预告讨论", "100000001", RedeemSamples.Time(12, 4, 12)));

        var post = Assert.Single(RedeemParser.ReadSearch(json) ?? []);
        Assert.Equal("《鸣潮》年度篇章启幕，4.0版本前瞻通讯预告", post.Title);
        Assert.True(RedeemParser.IsPreview(post));
        Assert.False(RedeemParser.IsReview(post));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{\"code\":500,\"data\":{}}")]
    [InlineData("{\"code\":200,\"data\":null}")]
    public void 内容不对_返回空(string json)
    {
        Assert.Null(RedeemParser.ReadSearch(json));
        Assert.Null(RedeemParser.ReadList(json));
        Assert.Null(RedeemParser.ReadPostText(json));
        Assert.Null(RedeemParser.ReadComments(json));
    }

    private static RedeemCodes? Official(string text) => RedeemParser.ReadOfficialCodes(
        [new RedeemComment("100000001", "什么时候发"), new RedeemComment(RedeemParser.OfficialUserId, text)],
        RedeemSamples.Time(12, 11, 20, 40));
}
