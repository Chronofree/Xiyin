using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Xiyin.Core;
using Xiyin.Core.Resource;
using Xunit.Abstractions;

namespace Xiyin.Tests.Resource;

public sealed class RealDownloadTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task 本机实测_读文件清单_下载一个小文件_范围请求()
    {
        if (Environment.GetEnvironmentVariable("XIYIN_REAL_NETWORK") != "1")
        {
            output.WriteLine("未开启 XIYIN_REAL_NETWORK，跳过。");
            return;
        }

        using var provider = new ServiceCollection().AddXiyinCore().BuildServiceProvider();
        var index = await provider.GetRequiredService<IResourceIndexSource>().GetAsync();
        Assert.NotNull(index);
        var pack = index.Current.PacksOf("UHD")!.First(p => p.Name == "common");

        var files = await provider.GetRequiredService<IResourceManifestSource>()
            .GetFilesAsync(index.CdnUrls, pack.IndexFile, pack.IndexFileMd5);
        output.WriteLine($"common {pack.Version}：{files.Count} 个文件，分块的 {files.Count(f => f.Chunks.Count > 0)} 个");

        // 小文件：完整下载并核对
        var small = files.Where(f => f.Chunks.Count == 0 && f.Size is > 0 and < 256 * 1024).OrderBy(f => f.Size).First();
        var downloader = provider.GetRequiredService<FileDownloader>();
        var progress = new TransferProgress(small.Size, TimeProvider.System);
        await downloader.DownloadAsync(
            small, pack.BaseUrl, new CdnPool(index.CdnUrls), ResourcePaths.Resolve(_root, small.Dest), progress, default);
        output.WriteLine($"下载 {small.Dest}（{small.Size} 字节）核对通过");
        Assert.Equal(small.Size, progress.DoneBytes);

        // 分块文件：只请求前 1 KB，确认服务器支持范围请求
        var big = files.First(f => f.Chunks.Count > 0);
        using var http = FileDownloader.CreateHttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, ResourceUrls.Build(index.CdnUrls[0], pack.BaseUrl, big.Dest));
        request.Headers.Range = new RangeHeaderValue(0, 1023);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        output.WriteLine($"范围请求 {big.Dest}：{(int)response.StatusCode} {response.Content.Headers.ContentRange}");
        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal(big.Size, response.Content.Headers.ContentRange?.Length);
    }
}
