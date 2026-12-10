using Xiyin.Core.Screenshot;
using static Xiyin.Tests.Screenshot.ScreenshotSamples;

namespace Xiyin.Tests.Screenshot;

public sealed class ScreenshotGroupsTests
{
    [Fact]
    public void 按日历日分组_组标题()
    {
        var items = new[]
        {
            At(2026, 11, 19, 20, 31),
            At(2026, 11, 19, 0, 30),
            At(2026, 11, 18, 23, 59),
            At(2026, 11, 15, 10, 0),
            At(2025, 3, 2, 12, 0),
        };

        var groups = ScreenshotGroups.Build(items, Zone, Today);

        Assert.Equal(new[] { "今天", "昨天", "11月15日 周日", "2025年3月2日 周日" }, groups.Select(g => g.Title));
        Assert.Equal(new[] { 2, 1, 1, 1 }, groups.Select(g => g.Items.Count));
        Assert.Equal(new DateOnly(2026, 11, 19), groups[0].Day);
    }

    [Fact]
    public void 零点半算当天_不按4点分天()
    {
        var groups = ScreenshotGroups.Build(new[] { At(2026, 11, 19, 0, 30) }, Zone, Today);

        Assert.Equal("今天", Assert.Single(groups).Title);
    }

    [Fact]
    public void 没有截图_没有分组()
    {
        Assert.Empty(ScreenshotGroups.Build(Array.Empty<ScreenshotItem>(), Zone, Today));
    }
}