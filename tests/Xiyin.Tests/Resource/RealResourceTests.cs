using Microsoft.Extensions.DependencyInjection;
using Xiyin.Core;
using Xiyin.Core.Resource;
using Xunit.Abstractions;

namespace Xiyin.Tests.Resource;

public sealed class RealResourceTests(ITestOutputHelper output)
{
    [Fact]
    public async Task 本机实测_联网读取官方清单()
    {
        if (Environment.GetEnvironmentVariable("XIYIN_REAL_NETWORK") != "1")
        {
            output.WriteLine("未开启 XIYIN_REAL_NETWORK，跳过。");
            return;
        }

        using var provider = new ServiceCollection().AddXiyinCore().BuildServiceProvider();
        var index = await provider.GetRequiredService<IResourceIndexSource>().GetAsync();

        Assert.NotNull(index);
        Assert.NotEmpty(index.CdnUrls);
        foreach (var bundle in new[] { "UHD", "HD", "SD" })
        {
            var packs = index.Current.PacksOf(bundle);
            Assert.NotNull(packs);
            output.WriteLine($"{bundle}: {string.Join("、", packs.Select(p => $"{p.Name} {p.Version}（补丁 {p.Patches.Count} 个）"))}");
        }

        output.WriteLine($"预下载：{(index.Predownload is null ? "无" : "有")}");
    }
}
