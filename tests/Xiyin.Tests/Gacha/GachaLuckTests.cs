using Xiyin.Core.Gacha;
using Xiyin.Core.Theming;

namespace Xiyin.Tests.Gacha;

public sealed class GachaLuckTests
{
    private static readonly GachaCatalog Catalog = GachaCatalogProvider.LoadBuiltIn();

    [Theory]
    [InlineData(1, LuckTier.Luckiest)]
    [InlineData(13, LuckTier.Luckiest)]
    [InlineData(14, LuckTier.Lucky)]
    [InlineData(54, LuckTier.Lucky)]
    [InlineData(55, LuckTier.Average)]
    [InlineData(69, LuckTier.Average)]
    [InlineData(70, LuckTier.Unlucky)]
    [InlineData(73, LuckTier.Unlucky)]
    [InlineData(74, LuckTier.Unluckiest)]
    [InlineData(80, LuckTier.Unluckiest)]
    [InlineData(95, LuckTier.Unluckiest)]
    public void 抽数对应的档位(int pulls, LuckTier expected)
    {
        Assert.Equal(expected, GachaLuck.TierOf(GachaLuck.Score(pulls)));
    }

    [Fact]
    public void 概率加起来是1_综合概率和平均抽数接近公示()
    {
        var pulls = Enumerable.Range(1, GachaLuck.Pity).ToList();
        var average = pulls.Sum(n => n * GachaLuck.Chance(n));

        Assert.Equal(1, pulls.Sum(n => GachaLuck.Chance(n)), 10);
        Assert.Equal(54.10, average, 2);
        Assert.Equal(0.01848, 1 / average, 5);
        Assert.Equal(0, GachaLuck.Chance(0));
        Assert.Equal(0, GachaLuck.Chance(81));
    }

    [Fact]
    public void 抽数越多_欧气值越低()
    {
        for (var n = 2; n <= 79; n++)
        {
            Assert.True(GachaLuck.Score(n) < GachaLuck.Score(n - 1), $"第 {n} 抽");
        }
    }

    // 按每抽的概率一抽一抽地模拟，不用算好的结果
    [Fact]
    public void 随机模拟_各档占比相差不到1个百分点()
    {
        const int count = 200_000;
        var random = new Random(20261230);
        var tiers = new int[5];
        for (var i = 0; i < count; i++)
        {
            tiers[(int)GachaLuck.TierOf(GachaLuck.Score(DrawOnce(random)))]++;
        }

        var expected = new[] { 0.099, 0.253, 0.274, 0.300, 0.074 };
        for (var i = 0; i < tiers.Length; i++)
        {
            Assert.InRange((double)tiers[i] / count, expected[i] - 0.01, expected[i] + 0.01);
        }
    }

    [Fact]
    public void 不计入的_新手唤取_不认识的卡池_不评价()
    {
        Assert.Equal(GachaLuck.Score(30), GachaLuck.Rate(Catalog.Find(1), Pull(30)));
        Assert.NotNull(GachaLuck.Rate(Catalog.Find(6), Pull(30)));
        Assert.Null(GachaLuck.Rate(Catalog.Find(1), Pull(30) with { Excluded = true }));
        Assert.Null(GachaLuck.Rate(Catalog.Find(5), Pull(30)));
        Assert.Null(GachaLuck.Rate(Catalog.Find(99), Pull(30)));
    }

    [Theory]
    [InlineData(62, "普通 · 比约 61% 的情况更早出五星")]
    [InlineData(31, "偏欧 · 比约 78% 的情况更早出五星")]
    [InlineData(1, "欧皇 · 比超过 99% 的情况更早出五星")]
    [InlineData(80, "非酋 · 比不到 1% 的情况更早出五星")]
    public void 悬停说明(int pulls, string expected)
    {
        Assert.Equal(expected + "\n按概率估算，不是和其他玩家比较", GachaText.LuckNote(GachaLuck.Score(pulls)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 颜色从红经过黄到绿_没有跳变(bool dark)
    {
        var previous = LuckColors.For(0, dark);
        for (var i = 1; i <= 100; i++)
        {
            var color = LuckColors.For(i / 100.0, dark);
            Assert.True(ColorMath.ToOklch(color).H >= ColorMath.ToOklch(previous).H - 1, $"{i}%");
            Assert.True(ColorMath.OklabDistance(previous, color) < 0.02, $"{i}%");
            previous = color;
        }
    }

    [Theory]
    [InlineData(true, "#FF6B6B", "#F2CF5B", "#5BD68A")]
    [InlineData(false, "#D23B33", "#B58900", "#1B9150")]
    public void 颜色的三个取色点(bool dark, string bad, string middle, string good)
    {
        Assert.Equal(bad, LuckColors.For(0, dark).ToHex());
        Assert.Equal(middle, LuckColors.For(0.5, dark).ToHex());
        Assert.Equal(good, LuckColors.For(1, dark).ToHex());
    }

    private static int DrawOnce(Random random)
    {
        var rate = 0.008;
        for (var n = 1; ; n++)
        {
            rate += n switch
            {
                < 66 => 0,
                <= 70 => 0.04,
                <= 75 => 0.08,
                <= 78 => 0.10,
                _ => 1,
            };
            if (random.NextDouble() < rate)
            {
                return n;
            }
        }
    }

    private static FiveStarPull Pull(int pulls) =>
        new(new GachaRecord("p1", "id", 1, DateTimeOffset.UnixEpoch, "1203", "安可", "角色", 5, 1), pulls, FiftyFiftyResult.Won);
}
