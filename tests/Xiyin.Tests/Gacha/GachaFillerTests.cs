using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaFillerTests
{
    private static readonly GachaItems Items = new(
        GachaRecordIds.Assign("100000001", 1,
        [
            GachaSamples.Item("2026-11-12 11:16:31", "四星", "4", "角色", 4),
            GachaSamples.Item("2026-11-12 11:16:30", "三星", "3"),
        ]));

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(1, 9, 0)]
    [InlineData(1, 5, 5)]
    [InlineData(79, 0, 9)]
    [InlineData(79, 9, 9)]
    [InlineData(12, 3, 8)]
    public void 和前后的记录合起来_不会连续10个三星(int count, int before, int after)
    {
        for (var seed = 0; seed < 200; seed++)
        {
            var filled = GachaFiller.Generate(count, before, after, Items, new Random(seed));

            Assert.Equal(count, filled.Count);
            var ranks = Enumerable.Repeat(3, before).Concat(filled.Select(i => i.Rank)).Concat(Enumerable.Repeat(3, after));
            var streak = 0;
            foreach (var rank in ranks)
            {
                streak = rank == 3 ? streak + 1 : 0;
                Assert.True(streak < 10, $"种子 {seed} 出现连续 10 个三星");
            }
        }
    }
}
