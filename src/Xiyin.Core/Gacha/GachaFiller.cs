namespace Xiyin.Core.Gacha;

// 按抽卡规则随机生成五星之间的三星和四星
public static class GachaFiller
{
    // 四星的基础概率；连续 9 个三星后必出四星
    public const double FourStarChance = 0.06;
    public const int MaxThreeStars = 9;

    // before、after：补的位置前后各有几个连续的三星
    public static IReadOnlyList<GachaItem> Generate(int count, int before, int after, GachaItems items, Random random)
    {
        var result = new List<GachaItem>(count);
        var streak = before;
        for (var i = 1; i <= count; i++)
        {
            var joinsAfter = i == count && streak + 1 + after > MaxThreeStars;
            var fourStar = streak >= MaxThreeStars || joinsAfter || random.NextDouble() < FourStarChance;
            var source = fourStar ? items.FourStars : items.ThreeStars;
            result.Add(source[random.Next(source.Count)]);
            streak = fourStar ? 0 : streak + 1;
        }

        return result;
    }
}
