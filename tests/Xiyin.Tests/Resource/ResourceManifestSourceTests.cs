using System.Net;
using System.Security.Cryptography;
using System.Text;
using Xiyin.Core.Resource;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class ResourceManifestSourceTests
{
    private const string IndexFile = "launcher/g/3.8.0/uhd/indexFile.json";
    private const string Manifest = """{"resource":[{"dest":"Client/a.pak","md5":"aa","size":3}],"tagGroups":[]}""";
    private static readonly string[] Cdns = ["https://a.example/", "https://b.example/"];
    private static readonly string Md5 = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(Manifest)));

    private static string UrlOn(string cdn) => ResourceUrls.Build(cdn, "", IndexFile);

    [Fact]
    public async Task 核对通过_返回文件列表()
    {
        var handler = new FakeHttpHandler(new() { [UrlOn(Cdns[0])] = (HttpStatusCode.OK, Manifest) });

        var files = await new ResourceManifestSource(new HttpClient(handler)).GetFilesAsync(Cdns, IndexFile, Md5);

        Assert.Equal("Client/a.pak", files.Single().Dest);
        Assert.Single(handler.RequestedUrls);
    }

    [Fact]
    public async Task 第一个服务器内容不对_换下一个()
    {
        var handler = new FakeHttpHandler(new()
        {
            [UrlOn(Cdns[0])] = (HttpStatusCode.OK, Manifest + " "),
            [UrlOn(Cdns[1])] = (HttpStatusCode.OK, Manifest),
        });

        var files = await new ResourceManifestSource(new HttpClient(handler)).GetFilesAsync(Cdns, IndexFile, Md5);

        Assert.Single(files);
        Assert.Equal(2, handler.RequestedUrls.Count);
    }

    [Fact]
    public async Task 都连不上_报网络错误()
    {
        var handler = new FakeHttpHandler([]);

        var error = await Assert.ThrowsAsync<ResourceTaskException>(() =>
            new ResourceManifestSource(new HttpClient(handler)).GetFilesAsync(Cdns, IndexFile, Md5));

        Assert.Equal(ResourceError.Network, error.Error);
        Assert.Equal(IndexFile, error.Detail);
    }

    [Fact]
    public async Task 内容都核对不通过_报核对失败()
    {
        var handler = new FakeHttpHandler(new()
        {
            [UrlOn(Cdns[0])] = (HttpStatusCode.OK, Manifest),
            [UrlOn(Cdns[1])] = (HttpStatusCode.OK, Manifest),
        });

        var error = await Assert.ThrowsAsync<ResourceTaskException>(() =>
            new ResourceManifestSource(new HttpClient(handler)).GetFilesAsync(Cdns, IndexFile, "0000"));

        Assert.Equal(ResourceError.VerifyFailed, error.Error);
    }
}
