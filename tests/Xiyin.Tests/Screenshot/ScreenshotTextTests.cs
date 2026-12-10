using Xiyin.Core.Screenshot;
using static Xiyin.Tests.Screenshot.ScreenshotSamples;

namespace Xiyin.Tests.Screenshot;

public sealed class ScreenshotTextTests
{
    [Fact]
    public void 说明_没有截图为空()
    {
        Assert.Equal("", ScreenshotText.Summary(Array.Empty<ScreenshotItem>(), Zone, Today));
    }

    [Fact]
    public void 说明_只有一天()
    {
        Assert.Equal("共 1 张 · 10月5日", ScreenshotText.Summary(new[] { At(2026, 10, 5, 17, 12) }, Zone, Today));
    }

    [Fact]
    public void 说明_今年内的范围不写年份()
    {
        var items = new[] { At(2026, 11, 19, 20, 31), At(2026, 11, 1, 9, 0), At(2026, 10, 5, 17, 12) };

        Assert.Equal("共 3 张 · 10月5日 – 11月19日", ScreenshotText.Summary(items, Zone, Today));
    }

    [Fact]
    public void 说明_跨年两端都写年份()
    {
        var items = new[] { At(2026, 11, 19, 20, 31), At(2025, 3, 2, 12, 0) };

        Assert.Equal("共 2 张 · 2025年3月2日 – 2026年11月19日", ScreenshotText.Summary(items, Zone, Today));
    }

    [Fact]
    public void 说明_张数有千位分隔()
    {
        var items = Enumerable.Range(0, 1234).Select(_ => At(2026, 11, 19, 20, 31)).ToList();

        Assert.Equal("共 1,234 张 · 11月19日", ScreenshotText.Summary(items, Zone, Today));
    }

    [Fact]
    public void 大图时间和格子时间()
    {
        var item = At(2026, 11, 19, 20, 31);

        Assert.Equal("2026年11月19日 20:31", ScreenshotText.TakenTime(item, Zone));
        Assert.Equal("20:31", ScreenshotText.TileTime(item, Zone));
    }

    [Fact]
    public void 第几张()
    {
        Assert.Equal("1 / 342", ScreenshotText.Position(0, 342));
        Assert.Equal("12 / 1,234", ScreenshotText.Position(11, 1234));
    }
}