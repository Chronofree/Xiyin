using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class LauncherIndexParserTests
{
    [Fact]
    public void 读出下载服务器_只要https并统一以斜杠结尾()
    {
        var index = LauncherIndexParser.Parse(ResourceSamples.Index)!;

        Assert.Equal(new[] { "https://cdn-a.example/", "https://cdn-b.example/" }, index.CdnUrls);
    }

    [Fact]
    public void 读出资源包_缺少必填字段的跳过()
    {
        var index = LauncherIndexParser.Parse(ResourceSamples.Index)!;

        Assert.Equal(3, index.Current.Packs.Count);
        Assert.False(index.Current.Packs.ContainsKey("broken"));

        var uhd = index.Current.Packs["UHD"];
        Assert.Equal("uhd", uhd.Name);
        Assert.Equal("3.8.0", uhd.Version);
        Assert.Equal("g/3.8.0/uhd/indexFile.json", uhd.IndexFile);
        Assert.Equal("520948a402cd2a8b2b2d7b4543da5701", uhd.IndexFileMd5);
        Assert.Equal("g/3.8.0/zip/", uhd.BaseUrl);
        Assert.Equal(66870965809, uhd.Size);
        Assert.Null(index.Current.Packs["hd"].IndexFileMd5);
        Assert.Empty(index.Current.Packs["hd"].Patches);
    }

    [Fact]
    public void 读出补丁_所需空间没写时为空()
    {
        var common = LauncherIndexParser.Parse(ResourceSamples.Index)!.Current.Packs["common"];

        Assert.Equal(2, common.Patches.Count);
        Assert.Null(common.PatchFrom("3.0.0")!.RequiredDiskSpace);

        var patch = common.PatchFrom("3.7.1")!;
        Assert.Equal(9123456789, patch.Size);
        Assert.Equal(7285603441, patch.RequiredDiskSpace);
        Assert.Equal("g/3.8.0/common/3.7.1/resources", patch.BaseUrl);
        Assert.Null(common.PatchFrom("3.6.0"));
    }

    [Fact]
    public void 包体由资源包组成_缺少资源包时为空()
    {
        var current = LauncherIndexParser.Parse(ResourceSamples.Index)!.Current;

        Assert.Equal(new[] { "common", "uhd" }, current.PacksOf("uhd")!.Select(p => p.Name));
        Assert.Null(current.PacksOf("SD"));   // 清单里没有 sd 资源包
        Assert.Null(current.PacksOf("XHD"));
    }

    [Fact]
    public void 读出关键文件列表()
    {
        var index = LauncherIndexParser.Parse(ResourceSamples.Index)!;

        Assert.Equal(
            new[] { "Client/Binaries/Win64/Client-Win64-Shipping.exe", "Wuthering Waves.exe" },
            index.KeyFiles);
    }

    [Fact]
    public void 读出校验白名单_去掉重复()
    {
        var whitelist = LauncherIndexParser.Parse(ResourceSamples.Index)!.CheckWhitelist;

        Assert.Equal(
            new[] { "Client/Config/RTX.json", "Engine/Extras/Redist/en-us/UE4PrereqSetup_x64.exe", "Client/Saved/" },
            whitelist);
    }

    [Theory]
    [InlineData("Client/Saved/Resources/3.8.0/a.pak", true)]
    [InlineData("client/saved/x.pak", true)]
    [InlineData("Client/Config/RTX.json", true)]
    [InlineData("Client/Config/RTX.json.bak", false)]
    [InlineData("Client/SavedGames/a.pak", false)]
    [InlineData("Client/Content/Paks/a.pak", false)]
    public void 白名单_以斜杠结尾的是目录_其他按整个路径(string dest, bool skipped)
    {
        var whitelist = LauncherIndexParser.Parse(ResourceSamples.Index)!.CheckWhitelist;

        Assert.Equal(skipped, ResourceWhitelist.IsSkipped(dest, whitelist));
    }

    [Fact]
    public void 没有预下载时为空()
    {
        Assert.Null(LauncherIndexParser.Parse(ResourceSamples.Index)!.Predownload);
    }

    [Fact]
    public void 预下载没写包体时_沿用当前的包体()
    {
        var predownload = LauncherIndexParser.Parse(ResourceSamples.IndexWithPredownload)!.Predownload!;

        Assert.Equal("3.9.0", predownload.Packs["uhd"].Version);
        Assert.Equal(new[] { "common", "uhd" }, predownload.PacksOf("UHD")!.Select(p => p.Name));
        Assert.Null(predownload.PacksOf("HD"));   // 预下载里没有 hd 资源包
    }

    [Theory]
    [InlineData("不是 JSON")]
    [InlineData("[]")]
    [InlineData("""{"cdnList":[],"resourcePacks":{},"bundles":{}}""")]
    [InlineData("""{"resourcePacks":[]}""")]
    public void 不是合法清单_返回null(string json)
    {
        Assert.Null(LauncherIndexParser.Parse(json));
    }
}
