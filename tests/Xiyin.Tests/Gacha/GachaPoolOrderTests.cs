using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaPoolOrderTests
{
    private static readonly GachaCatalog Catalog = GachaCatalogProvider.LoadBuiltIn();

    [Fact]
    public void 新手卡池排在最后_其余按编号()
    {
        Assert.Equal(new[] { 1, 3, 8, 5, 6 }, Types(GachaPoolOrder.Arrange(Stats(6, 1, 5, 3, 8))));
    }

    [Fact]
    public void 新手卡池收起时_不能选中()
    {
        var pools = GachaPoolOrder.Arrange(Stats(1, 5, 6, 7, 2));

        Assert.Equal(new[] { 1, 2 }, Types(GachaPoolOrder.Selectable(pools, beginnerExpanded: false)));
        Assert.Equal(new[] { 1, 2, 5, 6, 7 }, Types(GachaPoolOrder.Selectable(pools, beginnerExpanded: true)));
    }

    [Fact]
    public void 只有新手卡池时_收起也能选中()
    {
        Assert.Equal(new[] { 5, 6 }, Types(GachaPoolOrder.Selectable(Stats(5, 6), beginnerExpanded: false)));
        Assert.Empty(GachaPoolOrder.Selectable([], beginnerExpanded: false));
    }

    [Fact]
    public void 数据文件里没有的卡池类型_不算新手卡池()
    {
        Assert.Equal(new[] { 14 }, Types(GachaPoolOrder.Selectable(Stats(14, 5), beginnerExpanded: false)));
    }

    private static IEnumerable<int> Types(IReadOnlyList<GachaPoolStats> pools) => pools.Select(s => s.Pool.Type);

    private static IReadOnlyList<GachaPoolStats> Stats(params int[] types) =>
        types.Select(t => GachaStats.Compute(Catalog.Find(t), [], Catalog.StandardFiveStars)).ToList();
}
