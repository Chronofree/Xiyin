using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xiyin.Core;
using Xiyin.Core.Wallpaper;
using Xunit.Abstractions;

namespace Xiyin.Tests.Wallpaper;

public sealed class RealWallpaperTests(ITestOutputHelper output)
{
    [Fact]
    public async Task 本机实测_联网取官方当期壁纸()
    {
        if (Environment.GetEnvironmentVariable("XIYIN_REAL_NETWORK") != "1")
        {
            output.WriteLine("未开启 XIYIN_REAL_NETWORK，跳过。");
            return;
        }

        // 用汐音实际的配置（依赖注入）跑完整流程：取 index.json → 取背景配置 → 解析
        using var provider = new ServiceCollection().AddXiyinCore().BuildServiceProvider();
        var stopwatch = Stopwatch.StartNew();
        var wallpaper = await provider.GetRequiredService<IOfficialWallpaperSource>().GetCurrentAsync();

        output.WriteLine($"用时 {stopwatch.Elapsed.TotalSeconds:0.00} 秒，结果：{wallpaper}");
        Assert.NotNull(wallpaper);
        Assert.NotNull(wallpaper.ImageUrl);
    }
}