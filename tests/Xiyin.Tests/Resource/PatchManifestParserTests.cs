using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class PatchManifestParserTests
{
    // 2026-11-21 实测 uhd 3.7.1 → 3.8.0 补丁清单的节选
    private const string Json = """
        {
         "resource": [
          {"dest": "3.7.1_3.8.0_group_11_1793345393696.krpdiff", "md5": "4db002095fff3e966b9751f1a42cf19a", "size": 516},
          {"dest": "3.7.1_3.8.0_group_23_1793345713337.krpdiff", "md5": "daf26db545208aa788fdea58f66eb2f5", "size": 103459},
          {"dest": "Client/Content/UHD/pakchunk114-UHD-WindowsNoEditor.pak", "md5": "7baf7ed6aac0360e9ff6660a33dac9f2", "size": 133424223,
           "fromFolder": "launcher/game/G152/10003/3.8.0/10e39e1c915543e7bf1119671de8f0de/zip/",
           "chunkInfos": [{"start": 0, "end": 104857599, "md5": "678e4272a53033aa871517d58fd4b62f"}, {"start": 104857600, "end": 133424222, "md5": "9402d8ca2182428062dad2d4b8109a0a"}]}
         ],
         "deleteFiles": ["Client/Content/UHD/pakchunk52-UHD-WindowsNoEditor.pak", "Client/Content/UHD/pakchunk46-UHD-WindowsNoEditor.pak", "../outside.pak"],
         "groupInfos": [
          {"dest": "3.7.1_3.8.0_group_11_1793345393696.krpdiff",
           "srcFiles": [{"dest": "Client/Content/UHD/pakchunk28-UHD-WindowsNoEditor.pak", "md5": "92f2ead393ff4329554e75b623f7deca", "size": 158514680}],
           "dstFiles": [{"dest": "Client/Content/UHD/pakchunk28-UHD-WindowsNoEditor.pak", "md5": "716751e94fb8fbc095eb0ba39877ad3f", "size": 158514680,
                         "chunkInfos": [{"start": 0, "end": 104857599, "md5": "79cc23c359f3548af8e222f80b18b155"}, {"start": 104857600, "end": 158514679, "md5": "c90827c4f1a967350da9a67dcb27aeff"}]}]},
          {"dest": "3.7.1_3.8.0_group_23_1793345713337.krpdiff",
           "srcFiles": [{"dest": "Client/Content/UHD/pakchunk50-UHD-WindowsNoEditor.pak", "md5": "a196009578b16f4ab0923b6b1e61bc78", "size": 170920614},
                        {"dest": "Client/Content/UHD/pakchunk50-UHD-WindowsNoEditor.sig", "md5": "13d823a97d262f8caaf911ffaabf4434", "size": 10964}],
           "dstFiles": [{"dest": "Client/Saved/Resources/3.8.0/Option_Pack_DianDaoTa_UHD/Base/pakchunk50-UHD-WindowsNoEditor.pak", "md5": "b8e610c042aa4fbd70f25f241503b763", "size": 170920614,
                         "chunkInfos": [{"start": 0, "end": 104857599, "md5": "2b0b89bb7d2662b978b1923623e0050b"}, {"start": 104857600, "end": 170920613, "md5": "56d5da20ce294e955b827f10b3fe1e77"}]},
                        {"dest": "Client/Saved/Resources/3.8.0/Option_Pack_DianDaoTa_UHD/Base/pakchunk50-UHD-WindowsNoEditor.sig", "md5": "625ef1f1f17d6513ec02a861c421ebcd", "size": 10964}]},
          {"dest": "no-targets.krpdiff", "srcFiles": [], "dstFiles": []}
         ],
         "applyTypes": ["group"],
         "tagGroups": {"min": {"exclude_prefixes": ["Client/Saved/Resources/"]}}
        }
        """;

    [Fact]
    public void 读出要下载的文件_整个替换的文件带完整资源包目录()
    {
        var manifest = PatchManifestParser.Parse(Json)!;

        Assert.Equal(3, manifest.Files.Count);
        Assert.Null(manifest.Files[0].FromFolder);
        Assert.Equal(
            "launcher/game/G152/10003/3.8.0/10e39e1c915543e7bf1119671de8f0de/zip/",
            manifest.Files[2].FromFolder);
        Assert.Equal(2, manifest.Files[2].File.Chunks.Count);
    }

    [Fact]
    public void 读出补丁组_来源和目标文件()
    {
        var manifest = PatchManifestParser.Parse(Json)!;

        Assert.Equal(2, manifest.Groups.Count);
        var group = manifest.Groups[1];
        Assert.Equal("3.7.1_3.8.0_group_23_1793345713337.krpdiff", group.Diff);
        Assert.Equal(2, group.Sources.Count);
        Assert.Equal("a196009578b16f4ab0923b6b1e61bc78", group.Sources[0].Md5);
        Assert.Equal(2, group.Targets.Count);
        Assert.Equal(2, group.Targets[0].Chunks.Count);
        Assert.Empty(group.Targets[1].Chunks);
    }

    [Fact]
    public void 补丁文件和整个替换的文件分开()
    {
        var manifest = PatchManifestParser.Parse(Json)!;

        Assert.Equal(2, manifest.DiffFiles.Count());
        Assert.Equal("Client/Content/UHD/pakchunk114-UHD-WindowsNoEditor.pak", manifest.WholeFiles.Single().File.Dest);
    }

    [Fact]
    public void 要删除的文件_跳出目录的忽略()
    {
        var manifest = PatchManifestParser.Parse(Json)!;

        Assert.Equal(
            new[] { "Client/Content/UHD/pakchunk52-UHD-WindowsNoEditor.pak", "Client/Content/UHD/pakchunk46-UHD-WindowsNoEditor.pak" },
            manifest.DeleteFiles);
    }

    [Fact]
    public void 精简模式_跳过目标全在排除路径下的组()
    {
        var manifest = PatchManifestParser.Parse(Json)!;

        Assert.Equal(new[] { "Client/Saved/Resources/" }, manifest.MinimalExcludes);
        Assert.Equal(2, manifest.GroupsFor(ResourceMode.Full).Count());
        Assert.Equal("3.7.1_3.8.0_group_11_1793345393696.krpdiff", manifest.GroupsFor(ResourceMode.Minimal).Single().Diff);
        Assert.Single(manifest.WholeFilesFor(ResourceMode.Minimal));
        Assert.False(manifest.IsSkipped("Client/Saved/Resources/x.pak", ResourceMode.Full));
    }

    [Fact]
    public void 没有精简标记_精简和全量一样()
    {
        var manifest = PatchManifestParser.Parse(Json.Replace("\"tagGroups\"", "\"otherTags\"", StringComparison.Ordinal))!;

        Assert.Empty(manifest.MinimalExcludes);
        Assert.Equal(2, manifest.GroupsFor(ResourceMode.Minimal).Count());
    }

    [Theory]
    [InlineData("不是 JSON")]
    [InlineData("""{"deleteFiles":[]}""")]
    public void 不是补丁清单_返回null(string json)
    {
        Assert.Null(PatchManifestParser.Parse(json));
    }
}
