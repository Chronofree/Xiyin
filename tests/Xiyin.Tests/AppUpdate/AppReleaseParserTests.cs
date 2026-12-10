using Xiyin.Core.AppUpdate;

namespace Xiyin.Tests.AppUpdate;

public sealed class AppReleaseParserTests
{
    private const string Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private static string Json(string tag = "v0.6.0", bool draft = false, bool prerelease = false, string digest = "\"sha256:" + Hash + "\"") => $$"""
        {
          "tag_name": "{{tag}}",
          "draft": {{(draft ? "true" : "false")}},
          "prerelease": {{(prerelease ? "true" : "false")}},
          "html_url": "https://example.com/releases/v0.6.0",
          "body": "- 新增自更新\n- 修复若干问题",
          "assets": [
            { "name": "Xiyin.Converter.exe", "size": 100, "browser_download_url": "https://example.com/c.exe", "digest": null },
            { "name": "Xiyin-v0.6.0-win-x64.zip", "size": 2048, "browser_download_url": "https://example.com/x.zip", "digest": {{digest}} }
          ]
        }
        """;

    [Fact]
    public void 读出版本_说明和更新包()
    {
        var release = AppReleaseParser.Parse(Json())!;

        Assert.Equal(new Version(0, 6, 0), release.Version);
        Assert.Equal("v0.6.0", release.Tag);
        Assert.Contains("新增自更新", release.Notes);
        Assert.Equal("https://example.com/releases/v0.6.0", release.PageUrl);
        Assert.Equal("Xiyin-v0.6.0-win-x64.zip", release.Package!.Name);
        Assert.Equal(2048, release.Package.Size);
        Assert.Equal(Hash, release.Package.Sha256);
    }

    [Fact]
    public void 草稿和预发布不算()
    {
        Assert.Null(AppReleaseParser.Parse(Json(draft: true)));
        Assert.Null(AppReleaseParser.Parse(Json(prerelease: true)));
    }

    [Fact]
    public void 没有校验值时为null()
    {
        Assert.Null(AppReleaseParser.Parse(Json(digest: "null"))!.Package!.Sha256);
        Assert.Null(AppReleaseParser.Parse(Json(digest: "\"md5:abc\""))!.Package!.Sha256);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{坏的")]
    [InlineData("""{"tag_name":"最新版"}""")]
    public void 内容不对时为null(string json)
    {
        Assert.Null(AppReleaseParser.Parse(json));
    }

    [Fact]
    public void 文件名版本对不上时_取任一更新包()
    {
        AppAsset[] assets =
        [
            new("notes.txt", 1, "u1", null),
            new("Xiyin-v0.6.1-win-x64.zip", 2, "u2", null),
        ];

        Assert.Equal("u2", AppReleaseParser.PickPackage(assets, new Version(0, 6, 0))!.Url);
        Assert.Null(AppReleaseParser.PickPackage([assets[0]], new Version(0, 6, 0)));
    }

    [Theory]
    [InlineData("v0.6.0", "0.6.0")]
    [InlineData("0.6", "0.6.0")]
    [InlineData("V1.2.3-beta", "1.2.3")]
    [InlineData("0.5.0+abc123", "0.5.0")]
    public void 解析版本号(string text, string expected)
    {
        Assert.Equal(Version.Parse(expected), AppVersions.Parse(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("最新")]
    public void 版本号不对时为null(string? text)
    {
        Assert.Null(AppVersions.Parse(text));
    }

    [Fact]
    public void 安装更新的启动参数_来回转换()
    {
        var request = new ApplyUpdateRequest(@"D:\Apps\Xiyin", [120, 340]);

        var args = request.ToArguments();
        var parsed = ApplyUpdateRequest.Parse(args)!;

        Assert.True(ApplyUpdateRequest.IsRequested(args));
        Assert.Equal(request.AppDirectory, parsed.AppDirectory);
        Assert.Equal(new[] { 120, 340 }, parsed.WaitFor);
        Assert.Null(ApplyUpdateRequest.Parse(["--background"]));
    }
}
