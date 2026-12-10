using Xiyin.Core.About;

namespace Xiyin.Tests.About;

public sealed class AboutInfoTests
{
    [Fact]
    public void 开源组件都有许可证和https地址_名称不重复()
    {
        Assert.NotEmpty(AboutInfo.Components);
        Assert.All(AboutInfo.Components, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Name));
            Assert.False(string.IsNullOrWhiteSpace(c.License));
            Assert.StartsWith("https://", c.Url);
        });
        Assert.Equal(AboutInfo.Components.Length, AboutInfo.Components.Select(c => c.Name).Distinct().Count());
    }

    [Fact]
    public void 致谢都有https地址()
    {
        Assert.NotEmpty(AboutInfo.Credits);
        Assert.All(AboutInfo.Credits, c => Assert.StartsWith("https://", c.Url));
    }

    [Fact]
    public void 悬停提示_许可证和说明用点隔开_空的跳过()
    {
        Assert.Equal("MIT · 移植自 HDiffPatch", new AboutLink("A", "https://a", "MIT", "移植自 HDiffPatch").ToolTip);
        Assert.Equal("MIT", new AboutLink("A", "https://a", "MIT").ToolTip);
        Assert.Equal("功能参考", new AboutLink("A", "https://a", Note: "功能参考").ToolTip);
    }

    [Fact]
    public void 版权与LICENSE一致()
    {
        Assert.Equal("© 2026 Chronofree", AboutInfo.Copyright);
    }
}
