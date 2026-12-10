using Microsoft.Extensions.DependencyInjection;
using Xiyin.Core;
using Xiyin.Core.Resource;
using Xunit.Abstractions;

namespace Xiyin.Tests.Resource;

// 联网：下载当前清单里最小的一个官方补丁，在空目录上合成，确认能读出补丁头并按游戏目录的相对路径找旧文件
// 不读写游戏目录
public sealed class RealPatchTests(ITestOutputHelper output)
{
    [Fact]
    public async Task 实测_官方补丁能读出要用的旧文件()
    {
        if (Environment.GetEnvironmentVariable("XIYIN_REAL_PATCH") != "1")
        {
            output.WriteLine("未开启 XIYIN_REAL_PATCH，跳过。");
            return;
        }

        using var provider = new ServiceCollection().AddXiyinCore().BuildServiceProvider();
        var index = await provider.GetRequiredService<IResourceIndexSource>().GetAsync();
        Assert.NotNull(index);

        var manifests = provider.GetRequiredService<IResourceManifestSource>();
        PatchManifest? manifest = null;
        ResourcePatch? patch = null;
        foreach (var candidate in index.Current.Packs.Values.SelectMany(p => p.Patches).OrderBy(p => p.Size))
        {
            var found = await manifests.GetPatchAsync(index.CdnUrls, candidate.IndexFile, candidate.IndexFileMd5);
            if (found.Groups.Count > 0)
            {
                (manifest, patch) = (found, candidate);
                break;
            }
        }

        Assert.NotNull(manifest);
        Assert.NotNull(patch);
        var diff = manifest.Groups
            .Select(g => manifest.Files.First(f => f.File.Dest == g.Diff).File)
            .MinBy(f => f.Size)!;
        output.WriteLine($"补丁：从 {patch.FromVersion} 升级，{diff.Dest}（{diff.Size} 字节）");

        var root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var diffPath = Path.Combine(root, "patch", diff.Dest);
            await provider.GetRequiredService<FileDownloader>().DownloadAsync(
                diff, patch.BaseUrl, new CdnPool(index.CdnUrls), diffPath, new TransferProgress(diff.Size, TimeProvider.System), default);

            var game = Path.Combine(root, "game");
            Directory.CreateDirectory(game);
            var error = await Assert.ThrowsAsync<ResourceTaskException>(() =>
                new SharpPatchApplier().ApplyAsync(game, diffPath, Path.Combine(root, "out"), null, default));

            var missing = FindMissingFile(error);
            output.WriteLine($"缺少旧文件：{missing?.FileName}");
            Assert.NotNull(missing?.FileName);
            Assert.StartsWith(Path.Combine(game, "Client") + Path.DirectorySeparatorChar, missing.FileName, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static FileNotFoundException? FindMissingFile(Exception? error) => error switch
    {
        null => null,
        FileNotFoundException missing => missing,
        AggregateException all => all.InnerExceptions.Select(FindMissingFile).FirstOrDefault(e => e is not null),
        _ => FindMissingFile(error.InnerException),
    };
}
