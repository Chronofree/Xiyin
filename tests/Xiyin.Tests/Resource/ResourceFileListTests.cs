using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class ResourceFileListTests
{
    // 实测清单里的两条，外加几条有问题的
    private const string Json = """
        {
          "resource": [
            {"dest": "Client/Content/UHD/pakchunk102-UHD-WindowsNoEditor.pak", "md5": "CBCDA4D85750D9CFC68CCEFCE9B82CF4", "size": 39641839},
            {"dest": "Client/Content/UHD/pakchunk114-UHD-WindowsNoEditor.pak", "md5": "7baf7ed6aac0360e9ff6660a33dac9f2", "size": 133424223,
             "chunkInfos": [{"start": 0, "end": 104857599, "md5": "678e4272a53033aa871517d58fd4b62f"}, {"start": 104857600, "end": 133424222, "md5": "9402d8ca2182428062dad2d4b8109a0a"}]},
            {"dest": "../outside.txt", "md5": "aa", "size": 1},
            {"dest": "Client/no-md5.bin", "size": 1},
            {"dest": "Client/gap.pak", "md5": "bb", "size": 300,
             "chunkInfos": [{"start": 0, "end": 99, "md5": "c1"}, {"start": 150, "end": 299, "md5": "c2"}]},
            {"dest": "Client/short.pak", "md5": "cc", "size": 300,
             "chunkInfos": [{"start": 0, "end": 99, "md5": "c1"}]}
          ],
          "tagGroups": []
        }
        """;

    [Fact]
    public void 读出路径_MD5转小写_大小_分块()
    {
        var files = ResourceFileList.Parse(Json)!;

        Assert.Equal(4, files.Count);
        Assert.Equal("cbcda4d85750d9cfc68ccefce9b82cf4", files[0].Md5);
        Assert.Equal(39641839, files[0].Size);
        Assert.Empty(files[0].Chunks);

        var chunks = files[1].Chunks;
        Assert.Equal(2, chunks.Count);
        Assert.Equal(104857600, chunks[0].Length);
        Assert.Equal(133424222, chunks[1].End);
    }

    [Fact]
    public void 分块不连续或没覆盖整个文件_当作不分块()
    {
        var files = ResourceFileList.Parse(Json)!;

        Assert.Empty(files.Single(f => f.Dest == "Client/gap.pak").Chunks);
        Assert.Empty(files.Single(f => f.Dest == "Client/short.pak").Chunks);
    }

    [Fact]
    public void 跳出目录或缺少MD5的条目_跳过()
    {
        var files = ResourceFileList.Parse(Json)!;

        Assert.DoesNotContain(files, f => f.Dest.Contains(".."));
        Assert.DoesNotContain(files, f => f.Dest == "Client/no-md5.bin");
    }

    [Theory]
    [InlineData("不是 JSON")]
    [InlineData("""{"tagGroups":[]}""")]
    [InlineData("[]")]
    public void 不是文件清单_返回null(string json)
    {
        Assert.Null(ResourceFileList.Parse(json));
    }

    [Theory]
    [InlineData("Client/Content/a.pak", true)]
    [InlineData("Wuthering Waves.exe", true)]
    [InlineData("../a.pak", false)]
    [InlineData("Client/../../a.pak", false)]
    [InlineData("/Client/a.pak", false)]
    [InlineData("C:/Windows/a.dll", false)]
    [InlineData("Client//a.pak", false)]
    [InlineData("", false)]
    public void 路径只能是目录内的相对路径(string dest, bool expected)
    {
        Assert.Equal(expected, ResourcePaths.IsSafeRelative(dest));
    }

    [Theory]
    [InlineData("https://a.example/", "pkg/zip/", "Client/My File.bin", "https://a.example/pkg/zip/Client/My%20File.bin")]
    [InlineData("https://a.example", "/pkg/3.7.0/resources", "x/y.krpdiff", "https://a.example/pkg/3.7.0/resources/x/y.krpdiff")]
    [InlineData("https://a.example/", "", "launcher/g/indexFile.json", "https://a.example/launcher/g/indexFile.json")]
    public void 下载地址_逐段转义_空的部分跳过(string cdn, string baseUrl, string dest, string expected)
    {
        Assert.Equal(expected, ResourceUrls.Build(cdn, baseUrl, dest));
    }
}
