using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class ResourceCheckJsonTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 15, 0, 0, TimeSpan.FromHours(8));

    [Fact]
    public void 写出再读回_内容不变()
    {
        var original = new ResourceCheckResult(
            ResourceCheckState.UpdateAvailable,
            Now,
            "UHD",
            "3.7.1",
            "3.8.0",
            [
                new PackPlan("common", "3.7.1", "3.8.0", true, 9123456789, 7285603441),
                new PackPlan("uhd", "3.7.1", "3.8.0", false, 66870965809, 66870965809),
            ],
            new MinimalSizes(5000000000, 6000000000));

        var parsed = ResourceCheckJson.Parse(ResourceCheckJson.Write(original))!;

        Assert.Equal(original.State, parsed.State);
        Assert.Equal(original.CheckedAt, parsed.CheckedAt);
        Assert.Equal(original.Bundle, parsed.Bundle);
        Assert.Equal(original.LocalVersion, parsed.LocalVersion);
        Assert.Equal(original.TargetVersion, parsed.TargetVersion);
        Assert.Equal(original.PackPlans, parsed.PackPlans);
        Assert.Equal(original.Minimal, parsed.Minimal);
    }

    [Fact]
    public void 只有状态和时间_也能读回()
    {
        var parsed = ResourceCheckJson.Parse(
            ResourceCheckJson.Write(new ResourceCheckResult(ResourceCheckState.GameNotFound, Now)))!;

        Assert.Equal(ResourceCheckState.GameNotFound, parsed.State);
        Assert.Null(parsed.Bundle);
        Assert.Empty(parsed.PackPlans);
        Assert.Null(parsed.Minimal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("不是 JSON")]
    [InlineData("""{"state":"Unknown","checkedAt":"2026-11-21T15:00:00+08:00"}""")]
    [InlineData("""{"state":"UpToDate"}""")]
    public void 内容不对_返回null(string? json)
    {
        Assert.Null(ResourceCheckJson.Parse(json));
    }
}
