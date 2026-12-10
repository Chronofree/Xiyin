using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaPoolOrderTests
{
    private static readonly GachaCatalog Catalog = GachaCatalogProvider.LoadBuiltIn();

    [Fact]
    public void 新手卡池排在最后_其余按编号()
    {
        var arranged = GachaPoolOrder.Arrange(Stats(6, 1, 5, 3, 8), showBeginner: true);

        Assert.Equal(new[] { 1, 3, 8, 5, 6 }, arranged.Select(s => s.Pool.Type));
    }

    [Fact]
    public void 不显示新手卡池时去掉()
    {
        var arranged = GachaPoolOrder.Arrange(Stats(1, 5, 6, 7, 2), showBeginner: false);

        Assert.Equal(new[] { 1, 2 }, arranged.Select(s => s.Pool.Type));
    }

    [Fact]
    public void 数据文件里没有的卡池类型_不算新手卡池()
    {
        var arranged = GachaPoolOrder.Arrange(Stats(14, 5), showBeginner: false);

        Assert.Equal(new[] { 14 }, arranged.Select(s => s.Pool.Type));
    }

    private static IReadOnlyList<GachaPoolStats> Stats(params int[] types) =>
        types.Select(t => GachaStats.Compute(Catalog.Find(t), [], Catalog.StandardFiveStars)).ToList();
}