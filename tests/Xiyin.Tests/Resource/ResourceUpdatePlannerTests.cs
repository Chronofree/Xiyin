using Xiyin.Core.Game;
using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class ResourceUpdatePlannerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 15, 0, 0, TimeSpan.FromHours(8));

    private static readonly LauncherIndex Index = LauncherIndexParser.Parse(ResourceSamples.Index)!;
    private static readonly LauncherIndex WithPredownload = LauncherIndexParser.Parse(ResourceSamples.IndexWithPredownload)!;

    [Fact]
    public void 本机已是最新()
    {
        var result = ResourceUpdatePlanner.Plan(Index, "UHD", "3.8.0", Now);

        Assert.Equal(ResourceCheckState.UpToDate, result.State);
        Assert.Equal("3.8.0", result.TargetVersion);
        Assert.Empty(result.PackPlans);
        Assert.Equal(Now, result.CheckedAt);
    }

    [Fact]
    public void 有对应补丁_所需空间是下载量加最大的单个文件()
    {
        var result = ResourceUpdatePlanner.Plan(Index, "UHD", "3.7.1", Now);

        Assert.Equal(ResourceCheckState.UpdateAvailable, result.State);
        Assert.Equal("3.7.1", result.LocalVersion);
        Assert.Equal("3.8.0", result.TargetVersion);
        Assert.All(result.PackPlans, p => Assert.True(p.UsesPatch));
        Assert.Equal(9123456789 + 4989783749, result.DownloadBytes);
        Assert.Equal(9123456789 + 4989783749 + 1503111455, result.RequiredBytes);
    }

    [Fact]
    public void 没有对应补丁_按完整资源包计算()
    {
        var result = ResourceUpdatePlanner.Plan(Index, "UHD", "3.6.0", Now);

        Assert.Equal(ResourceCheckState.UpdateAvailable, result.State);
        Assert.All(result.PackPlans, p => Assert.False(p.UsesPatch));
        Assert.Equal(42602068827 + 66870965809, result.DownloadBytes);
        Assert.Equal(result.DownloadBytes, result.RequiredBytes);
    }

    [Fact]
    public void 部分资源包有补丁_各自计算_所需空间没写时为0()
    {
        var result = ResourceUpdatePlanner.Plan(Index, "UHD", "3.0.0", Now);

        var common = result.PackPlans.Single(p => p.Pack == "common");
        Assert.True(common.UsesPatch);
        Assert.Equal(42025052614, common.DownloadBytes);
        Assert.Equal(0, common.RequiredBytes);

        var uhd = result.PackPlans.Single(p => p.Pack == "uhd");
        Assert.False(uhd.UsesPatch);
        Assert.Equal(66870965809, uhd.DownloadBytes);
    }

    [Fact]
    public void 包体名称不区分大小写()
    {
        Assert.Equal(ResourceCheckState.UpToDate, ResourceUpdatePlanner.Plan(Index, "uhd", "3.8.0", Now).State);
    }

    [Theory]
    [InlineData("SD")]    // 清单缺少 sd 资源包
    [InlineData("XHD")]   // 清单没有这个包体
    public void 包体在清单里找不到_返回包体未知(string bundle)
    {
        var result = ResourceUpdatePlanner.Plan(Index, bundle, "3.8.0", Now);

        Assert.Equal(ResourceCheckState.BundleUnknown, result.State);
        Assert.Equal(bundle, result.Bundle);
    }

    [Fact]
    public void 本机版本比清单新_视为最新()
    {
        Assert.Equal(ResourceCheckState.UpToDate, ResourceUpdatePlanner.Plan(Index, "UHD", "3.9.0", Now).State);
    }

    [Fact]
    public void 已是最新且有预下载_提示预下载()
    {
        var result = ResourceUpdatePlanner.Plan(WithPredownload, "UHD", "3.8.0", Now);

        Assert.Equal(ResourceCheckState.PredownloadAvailable, result.State);
        Assert.Equal("3.9.0", result.TargetVersion);
        Assert.Equal(3000, result.DownloadBytes);
        Assert.Equal(8000, result.RequiredBytes);
    }

    [Fact]
    public void 有更新时不提示预下载()
    {
        var result = ResourceUpdatePlanner.Plan(WithPredownload, "UHD", "3.7.1", Now);

        Assert.Equal(ResourceCheckState.UpdateAvailable, result.State);
        Assert.Equal("3.8.0", result.TargetVersion);
    }

    [Fact]
    public void 预下载没有本机包体_视为最新()
    {
        Assert.Equal(ResourceCheckState.UpToDate, ResourceUpdatePlanner.Plan(WithPredownload, "HD", "3.8.0", Now).State);
    }

    [Fact]
    public void 多个包体_一起检查_共用的资源包只算一次()
    {
        ResourceBundle[] installed = [new("UHD", "uhd", "3.7.1"), new("HD", "hd", "3.7.1")];

        var result = ResourceUpdatePlanner.Plan(Index, installed, Now);

        Assert.Equal(ResourceCheckState.UpdateAvailable, result.State);
        Assert.Equal("UHD,HD", result.Bundle);
        Assert.Equal(new[] { "common", "uhd", "hd" }, result.PackPlans.Select(p => p.Pack));
        Assert.Equal(9123456789 + 4989783749 + 45786001512, result.DownloadBytes);
    }

    [Fact]
    public void 多个包体版本不同_共用的资源包按最低的版本()
    {
        ResourceBundle[] installed = [new("UHD", "uhd", "3.8.0"), new("HD", "hd", "3.7.1")];

        var result = ResourceUpdatePlanner.Plan(Index, installed, Now);

        Assert.Equal("3.7.1", result.LocalVersion);
        Assert.Equal(new[] { "common", "hd" }, result.PackPlans.Select(p => p.Pack));
        Assert.Equal("3.7.1", result.PackPlans.Single(p => p.Pack == "common").FromVersion);
    }

    [Fact]
    public void 没有版本的包体_不算安装()
    {
        ResourceBundle[] installed = [new("UHD", "uhd", "3.8.0"), new("HD", "hd")];

        var result = ResourceUpdatePlanner.Plan(Index, installed, Now);

        Assert.Equal(ResourceCheckState.UpToDate, result.State);
        Assert.Equal("UHD", result.Bundle);
    }

    [Fact]
    public void 多个包体里有一个清单里找不到_返回包体未知()
    {
        ResourceBundle[] installed = [new("UHD", "uhd", "3.8.0"), new("SD", "sd", "3.8.0")];

        Assert.Equal(ResourceCheckState.BundleUnknown, ResourceUpdatePlanner.Plan(Index, installed, Now).State);
    }

    [Theory]
    [InlineData("3.8.0", "3.7.1", true)]
    [InlineData("3.10.0", "3.9.0", true)]
    [InlineData("3.8.0", "3.8.0", false)]
    [InlineData("3.7.1", "3.8.0", false)]
    [InlineData("beta", "3.8.0", true)]
    [InlineData("beta", "BETA", false)]
    public void 版本比较(string remote, string local, bool expected)
    {
        Assert.Equal(expected, ResourceUpdatePlanner.IsNewer(remote, local));
    }
}
