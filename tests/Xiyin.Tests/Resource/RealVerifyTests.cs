using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xiyin.Core;
using Xiyin.Core.Game;
using Xiyin.Core.Resource;
using Xunit.Abstractions;

namespace Xiyin.Tests.Resource;

// 只读：核对本机游戏文件，不下载、不修改。要读一遍全部游戏文件，耗时较长
public sealed class RealVerifyTests(ITestOutputHelper output)
{
    [Fact]
    public async Task 本机实测_只核对不修复()
    {
        if (Environment.GetEnvironmentVariable("XIYIN_REAL_VERIFY") != "1")
        {
            output.WriteLine("未开启 XIYIN_REAL_VERIFY，跳过。");
            return;
        }

        using var provider = new ServiceCollection().AddXiyinCore().BuildServiceProvider();
        var info = provider.GetRequiredService<IGameInstallStore>().Get();
        Assert.NotNull(info);
        var bundle = ResourceBundles.ChooseDefault(info.Bundles, null)!;
        var index = await provider.GetRequiredService<IResourceIndexSource>().GetAsync();
        Assert.NotNull(index);
        var packs = index.Current.PacksOf(bundle.Name)!;
        output.WriteLine($"{info.Directory}：{bundle.Name} {bundle.Version}，清单 {string.Join("、", packs.Select(p => $"{p.Name} {p.Version}"))}");
        output.WriteLine($"白名单：{string.Join("、", index.CheckWhitelist)}");

        var manifests = provider.GetRequiredService<IResourceManifestSource>();
        var stopwatch = Stopwatch.StartNew();
        long total = 0;
        var broken = new List<string>();
        foreach (var pack in packs)
        {
            var files = (await manifests.GetFilesAsync(index.CdnUrls, pack.IndexFile, pack.IndexFileMd5))
                .Where(f => !ResourceWhitelist.IsSkipped(f.Dest, index.CheckWhitelist))
                .ToList();
            var progress = new TransferProgress(files.Sum(f => f.Size), TimeProvider.System);
            foreach (var file in files)
            {
                if (!await GameFileVerifier.IsIntactAsync(file, ResourcePaths.Resolve(info.Directory, file.Dest), progress, default))
                {
                    broken.Add(file.Dest);
                }
            }

            total += progress.TotalBytes;
            output.WriteLine($"{pack.Name}：核对 {files.Count} 个文件，{progress.TotalBytes / 1024.0 / 1024 / 1024:0.0} GB");
        }

        output.WriteLine($"用时 {stopwatch.Elapsed:mm\\:ss}，平均 {total / 1024.0 / 1024 / stopwatch.Elapsed.TotalSeconds:0} MB/s");
        output.WriteLine(broken.Count == 0 ? "全部正常" : $"有问题的文件 {broken.Count} 个：{string.Join("、", broken)}");
    }
}
