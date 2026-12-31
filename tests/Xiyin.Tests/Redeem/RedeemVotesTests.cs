using Xiyin.Core.Redeem;

namespace Xiyin.Tests.Redeem;

public sealed class RedeemVotesTests
{
    private readonly RedeemVotes _votes = new(RedeemSamples.Time(11, 6, 19, 40), ["OLDCODE"]);

    [Fact]
    public void 满3人才算_按人数取前3个()
    {
        Add(1, 5, "TESTCODEA TESTCODEB");
        Add(10, 4, "TESTCODEC");
        Add(20, 3, "TESTCODED");
        Add(30, 2, "TESTCODEE");

        Assert.True(_votes.IsEnough);
        Assert.Equal(["TESTCODEA", "TESTCODEB", "TESTCODEC"], _votes.Result()?.Codes);
        Assert.False(_votes.Result()?.IsOfficial);
    }

    [Fact]
    public void 同一个人发多次只算一次()
    {
        for (var i = 0; i < 5; i++)
        {
            Add(1, 2, "TESTCODEA");
        }

        Assert.Null(_votes.Result());
    }

    [Fact]
    public void 长期通用的_以前版本的_网址和小写的都不算()
    {
        Add(1, 5, "MINGCHAO666 OLDCODE testcode https://example.com/TESTCODEA abcTESTCODEB");

        Assert.Null(_votes.Result());
    }

    [Fact]
    public void 有效期_取最多人写的_人数相同取较早的()
    {
        Add(1, 3, "TESTCODEA 11月8日23:59截止");
        Add(4, 3, "TESTCODEA 11.8 17:00");
        Assert.Equal(RedeemSamples.Time(11, 8, 17), _votes.Result()?.ExpiresAt);

        Add(7, 1, "TESTCODEA 有效期至11月8日 23：59");
        Assert.Equal(RedeemSamples.Time(11, 8, 23, 59), _votes.Result()?.ExpiresAt);
        Assert.False(_votes.Result()?.IsEstimated);
    }

    [Fact]
    public void 没人写有效期_或者日期离得太远_按推算的()
    {
        Add(1, 3, "TESTCODEA 11月30日04:00更新");

        Assert.Equal(RedeemSamples.Time(11, 8, 23, 59), _votes.Result()?.ExpiresAt);
        Assert.True(_votes.Result()?.IsEstimated);
    }

    [Fact]
    public void 有效期跨年()
    {
        var votes = new RedeemVotes(RedeemSamples.Time(12, 30, 20), []);
        foreach (var (user, text) in RedeemSamples.People(1, 3, "TESTCODEA 1月1日23:59"))
        {
            votes.Add(new RedeemComment(user, text));
        }

        Assert.Equal(RedeemSamples.Time(12, 31, 23, 59).AddDays(1), votes.Result()?.ExpiresAt);
    }

    private void Add(int first, int count, string text)
    {
        foreach (var (user, content) in RedeemSamples.People(first, count, text))
        {
            _votes.Add(new RedeemComment(user, content));
        }
    }
}
