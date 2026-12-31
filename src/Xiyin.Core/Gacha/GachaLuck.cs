namespace Xiyin.Core.Gacha;

// 单个五星的欧非档位，从欧到非
public enum LuckTier
{
    Luckiest,
    Lucky,
    Average,
    Unlucky,
    Unluckiest,
}

// 按出五星花的抽数估算运气；0.8% 是官方公示的，66 抽以后的规律是玩家统计的推测
public static class GachaLuck
{
    public const int Pity = 80;

    private const double BaseRate = 0.008;

    // 从第 From 抽到第 To 抽，每抽比上一抽多 Step；最后一段之后必出
    private static readonly (int From, int To, double Step)[] Increases =
    [
        (66, 70, 0.04),
        (71, 75, 0.08),
        (76, 78, 0.10),
    ];

    // 正好在第 n 抽出五星的概率，下标是抽数
    private static readonly double[] Chances = BuildChances();

    // 下标是抽数
    private static readonly double[] Scores = BuildScores();

    // 正好在第 n 抽出五星的概率
    public static double Chance(int pulls) => pulls is >= 1 and <= Pity ? Chances[pulls] : 0;

    // 欧气值，0 到 1：比多少情况更早出五星，抽数相同的算一半
    public static double Score(int pulls) => Scores[Math.Clamp(pulls, 1, Pity)];

    public static LuckTier TierOf(double score) => score switch
    {
        >= 0.90 => LuckTier.Luckiest,
        >= 0.65 => LuckTier.Lucky,
        >= 0.35 => LuckTier.Average,
        >= 0.10 => LuckTier.Unlucky,
        _ => LuckTier.Unluckiest,
    };

    // 不评价时返回 null：不计入统计的、保底不是 80 抽的（新手唤取）、不认识的卡池
    public static double? Rate(GachaPool pool, FiveStarPull pull) =>
        pull.Excluded || !pool.IsKnown || pool.FiveStarPity != Pity ? null : Score(pull.Pulls);

    private static double[] BuildChances()
    {
        var chances = new double[Pity + 1];
        var rate = BaseRate;
        var notYet = 1.0;
        for (var n = 1; n <= Pity; n++)
        {
            if (n > Increases[^1].To)
            {
                rate = 1;
            }
            else
            {
                foreach (var (from, to, step) in Increases)
                {
                    rate += n >= from && n <= to ? step : 0;
                }
            }

            chances[n] = notYet * rate;
            notYet -= chances[n];
        }

        return chances;
    }

    private static double[] BuildScores()
    {
        var scores = new double[Pity + 1];
        var later = 0.0;
        for (var n = Pity; n >= 1; n--)
        {
            scores[n] = later + Chances[n] / 2;
            later += Chances[n];
        }

        return scores;
    }
}
