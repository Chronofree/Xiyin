using Xiyin.Core.Screenshot;
using static Xiyin.Tests.Screenshot.ScreenshotSamples;

namespace Xiyin.Tests.Screenshot;

public sealed class ScreenshotNavigatorTests
{
    private static readonly ScreenshotItem Newest = At(2026, 11, 19, 20, 31);
    private static readonly ScreenshotItem Middle = At(2026, 11, 18, 10, 0);
    private static readonly ScreenshotItem Oldest = At(2026, 10, 5, 17, 12);
    private static readonly ScreenshotItem[] Items = { Newest, Middle, Oldest };

    [Fact]
    public void 下一张是更早的_上一张是更新的()
    {
        Assert.Equal(Oldest, ScreenshotNavigator.Neighbor(Items, Middle.FilePath, 1));
        Assert.Equal(Newest, ScreenshotNavigator.Neighbor(Items, Middle.FilePath, -1));
    }

    [Fact]
    public void 到头返回空_不循环()
    {
        Assert.Null(ScreenshotNavigator.Neighbor(Items, Newest.FilePath, -1));
        Assert.Null(ScreenshotNavigator.Neighbor(Items, Oldest.FilePath, 1));
    }

    [Fact]
    public void 按路径找_不分大小写()
    {
        Assert.Equal(1, ScreenshotNavigator.IndexOf(Items, Middle.FilePath.ToUpperInvariant()));
    }

    [Fact]
    public void 当前截图已不在列表里()
    {
        Assert.Equal(-1, ScreenshotNavigator.IndexOf(Items, @"E:\没有.png"));
        Assert.Null(ScreenshotNavigator.Neighbor(Items, @"E:\没有.png", 1));
    }
}