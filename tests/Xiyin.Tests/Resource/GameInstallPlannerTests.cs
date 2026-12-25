using Xiyin.Core.Game;
using Xiyin.Core.Resource;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class GameInstallPlannerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    public GameInstallPlannerTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static ResourcePack Pack(string name, long size) => new(name, "3.8.0", $"{name}.json", null, "g/", size, size, []);

    private static readonly ResourceRelease Release = new(
        new Dictionary<string, ResourcePack>(StringComparer.OrdinalIgnoreCase)
        {
            ["common"] = Pack("common", 40),
            ["uhd"] = Pack("uhd", 60),
            ["hd"] = Pack("hd", 30),
            ["sd"] = Pack("sd", 15),
        },
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["SD"] = ["common", "sd"],
            ["UHD"] = ["common", "uhd"],
            ["HD"] = ["common", "hd"],
            ["Broken"] = ["common", "missing"],
        });

    [Fact]
    public void 包体按清晰度排序_清单里缺资源包的不列()
    {
        var options = GameInstallPlanner.Options(Release, []);

        Assert.Equal(new[] { "UHD", "HD", "SD" }, options.Select(o => o.Name));
        Assert.Equal(new[] { "极致", "高清", "流畅" }, options.Select(o => o.DisplayName));
        Assert.Equal(new[] { 100L, 70L, 55L }, options.Select(o => o.Size));
    }

    [Fact]
    public void 已安装极致_再加高清只算独有的资源包()
    {
        ResourceBundle[] installed = [new("UHD", "uhd", "3.8.0")];

        var options = GameInstallPlanner.Options(Release, installed);

        Assert.True(options[0].Installed);
        Assert.Equal(0, options[0].Size);
        Assert.Equal(30, options[1].Size);
        Assert.Equal(new[] { "hd" }, GameInstallPlanner.PacksToDownload(Release, ["HD"], installed)!.Select(p => p.Name));
    }

    [Fact]
    public void 独占大小_别的已安装包体也用的资源包不算()
    {
        ResourceBundle[] installed = [new("UHD", "uhd", "3.8.0"), new("HD", "hd", "3.8.0")];

        Assert.Equal(60, GameInstallPlanner.ExclusiveSize(Release, "UHD", installed));
        Assert.Equal(30, GameInstallPlanner.ExclusiveSize(Release, "HD", installed));
        Assert.Equal(100, GameInstallPlanner.ExclusiveSize(Release, "UHD", installed[..1]));
    }

    [Fact]
    public void 同时选两个包体_共用资源包只算一次()
    {
        Assert.Equal(130, GameInstallPlanner.DownloadSize(Release, ["UHD", "HD"], []));
    }

    [Fact]
    public void 包体缺资源包_返回null()
    {
        Assert.Null(GameInstallPlanner.PacksToDownload(Release, ["Broken"], []));
    }

    [Fact]
    public void 安装位置_默认新建子文件夹_已经是这个名字时不重复()
    {
        var picked = Path.Combine(_root, "Games");

        Assert.Equal(Path.Combine(picked, "Wuthering Waves Game"), InstallTarget.Resolve(picked, createSubfolder: true));
        Assert.Equal(picked, InstallTarget.Resolve(picked, createSubfolder: false));
        Assert.Equal(Path.Combine(picked, "Wuthering Waves Game"),
            InstallTarget.Resolve(Path.Combine(picked, "Wuthering Waves Game"), createSubfolder: true));
    }

    [Fact]
    public void 检查安装位置()
    {
        var target = Path.Combine(_root, "Game");
        Assert.Equal(InstallTargetStatus.Ok, InstallTarget.Check(target, null));

        Directory.CreateDirectory(target);
        Assert.Equal(InstallTargetStatus.Ok, InstallTarget.Check(target, null));

        File.WriteAllText(Path.Combine(target, "note.txt"), "");
        Assert.Equal(InstallTargetStatus.NotEmpty, InstallTarget.Check(target, null));
        Assert.Equal(InstallTargetStatus.Resume, InstallTarget.Check(target, new GameInstallRequest(target, ["UHD"])));

        Directory.CreateDirectory(Path.Combine(target, "Client"));
        File.WriteAllText(Path.Combine(target, "Wuthering Waves.exe"), "");
        Assert.Equal(InstallTargetStatus.ExistingGame, InstallTarget.Check(target, null));

        Assert.Equal(InstallTargetStatus.Invalid, InstallTarget.Check(Path.GetPathRoot(_root)!, null));
        Assert.Equal(InstallTargetStatus.Invalid, InstallTarget.Check("relative\\path", null));
    }

    [Fact]
    public void 上次没装完的临时目录_可以接着装()
    {
        var target = Path.Combine(_root, "Game");
        Directory.CreateDirectory(DownloadDirectory.ForVersion(target, "3.8.0"));

        Assert.Equal(InstallTargetStatus.Resume, InstallTarget.Check(target, null));
    }

    [Fact]
    public void 安装请求_保存读取清除()
    {
        var store = new GameInstallRequests(new InMemorySettingStore());
        Assert.Null(store.Get());

        store.Set(new GameInstallRequest(@"E:\Games\Wuthering Waves Game", ["UHD", "HD"]));
        var request = store.Get()!;
        Assert.Equal(@"E:\Games\Wuthering Waves Game", request.Directory);
        Assert.Equal(new[] { "UHD", "HD" }, request.Bundles);

        store.Clear();
        Assert.Null(store.Get());
    }

    [Theory]
    [InlineData("")]
    [InlineData("{坏的")]
    [InlineData("""{"directory":"E:\\G","bundles":[]}""")]
    public void 安装请求内容不对_当作没有(string json)
    {
        Assert.Null(GameInstallRequestJson.Parse(json));
    }
}
