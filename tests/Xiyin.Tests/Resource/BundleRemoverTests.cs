using Xiyin.Core.Game;
using Xiyin.Core.Resource;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class BundleRemoverTests : IDisposable
{
    private const string Version = "3.8.0";
    private const string Shared = "Client/Content/shared.pak";
    private const string UhdOnly = "Client/Content/UHD/e.pak";
    private const string UhdSaved = "Client/Saved/Resources/uhd.pak";
    private const string HdOnly = "Client/Content/HD/h.pak";
    private const string Screenshot = "Client/Saved/ScreenShot/1.png";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly string _game;
    private readonly DataPaths _paths;
    private readonly InMemorySettingStore _settings = new();
    private readonly FakeGameProcessMonitor _gameMonitor = new();
    private readonly FakeOfficialLauncherMonitor _launcher = new();
    private readonly FakeIndexSource _index;

    // 高清的清单里也有 shared.pak：同一个文件出现在两个独有的资源包里
    private readonly Dictionary<string, string[]> _manifests = new()
    {
        ["common"] = ["Wuthering Waves.exe", "Client/a.pak"],
        ["uhd"] = [UhdOnly, UhdSaved, Shared],
        ["hd"] = [HdOnly, Shared],
    };

    public BundleRemoverTests()
    {
        _game = Path.Combine(_root, "Wuthering Waves Game");
        var app = Path.Combine(_root, "app");
        Directory.CreateDirectory(app);
        _paths = new DataPaths(app, Path.Combine(_root, "fallback"));

        var packs = _manifests.Keys.ToDictionary(
            name => name,
            name => new ResourcePack(name, Version, name, null, "g/", 100, 100, []),
            StringComparer.OrdinalIgnoreCase);
        var bundles = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["UHD"] = ["common", "uhd"],
            ["HD"] = ["common", "hd"],
        };
        _index = new FakeIndexSource(new LauncherIndex([], new ResourceRelease(packs, bundles), null, [], ["Client/Saved/"]));

        foreach (var dest in _manifests.Values.SelectMany(f => f).Append(Screenshot))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(GamePath(dest))!);
            File.WriteAllBytes(GamePath(dest), new byte[100]);
        }
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string GamePath(string dest) => ResourcePaths.Resolve(_game, dest);

    private bool Exists(string dest) => File.Exists(GamePath(dest));

    private void Record(string version, params string[] bundles) => OfficialRecords.Write(
        _game,
        bundles.ToDictionary(b => b, b => _index.Index!.Current.Bundles[b]),
        version,
        [],
        _paths.OfficialRecordBackupDirectory,
        DateTimeOffset.UnixEpoch);

    private BundleRemover Create() => new(
        new GameInstallStore(new FakeGameLocator(_game), _settings, new ResourceBundleReader()),
        _settings,
        _index,
        new FakeManifests(_manifests),
        _gameMonitor,
        _launcher,
        _paths,
        TimeProvider.System);

    private async Task<ResourceTaskException> FailsAsync(string bundle)
    {
        var error = await Assert.ThrowsAsync<ResourceTaskException>(() => Create().RemoveAsync(bundle));
        Assert.True(Exists(UhdOnly));
        Assert.True(File.Exists(Path.Combine(_game, OfficialRecords.PackFolderName, "uhd.json")));
        return error;
    }

    [Fact]
    public async Task 只删独有的文件_共用的和清单外的不动()
    {
        Record(Version, "UHD", "HD");

        var result = await Create().RemoveAsync("UHD");

        Assert.Equal(new UninstallResult(200, 0), result);
        Assert.False(Exists(UhdOnly));
        Assert.False(Exists(UhdSaved));
        Assert.False(Directory.Exists(GamePath("Client/Content/UHD")));
        Assert.True(Exists(Shared));
        Assert.True(Exists(HdOnly));
        Assert.True(Exists("Client/a.pak"));
        Assert.True(Exists(Screenshot));
    }

    [Fact]
    public async Task 官方记录_去掉这个包体_其他保留_有备份()
    {
        Record(Version, "UHD", "HD");

        await Create().RemoveAsync("UHD");

        Assert.Equal("HD", Assert.Single(ResourceBundles.ReadFromGame(_game)).Name);
        Assert.False(File.Exists(Path.Combine(_game, OfficialRecords.PackFolderName, "uhd.json")));
        Assert.True(File.Exists(Path.Combine(_game, OfficialRecords.PackFolderName, "common.json")));
        var local = File.ReadAllText(Path.Combine(_game, OfficialRecords.LocalResourcesFileName));
        Assert.Contains("HD/h.pak", local);
        Assert.DoesNotContain("UHD/e.pak", local);
        Assert.Contains(
            Directory.EnumerateFiles(_paths.OfficialRecordBackupDirectory, "uhd.json", SearchOption.AllDirectories),
            f => f.Contains(OfficialRecords.PackFolderName));
    }

    [Fact]
    public async Task 没有资源包记录的文件夹_照常删除()
    {
        Record(Version, "UHD", "HD");
        Directory.Delete(Path.Combine(_game, OfficialRecords.PackFolderName), recursive: true);

        await Create().RemoveAsync("UHD");

        Assert.False(Exists(UhdOnly));
        Assert.Equal("HD", Assert.Single(ResourceBundles.ReadFromGame(_game)).Name);
    }

    [Fact]
    public async Task 改记录时出错_包体仍算已安装_文件不删_可以再试()
    {
        Record(Version, "UHD", "HD");
        var record = Path.Combine(_game, OfficialRecords.PackFolderName, "uhd.json");

        using (new FileStream(record, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await Assert.ThrowsAnyAsync<IOException>(() => Create().RemoveAsync("UHD"));
        }

        Assert.True(Exists(UhdOnly));
        Assert.Equal(2, ResourceBundles.ReadFromGame(_game).Count);

        await Create().RemoveAsync("UHD");
        Assert.False(Exists(UhdOnly));
    }

    [Theory]
    [InlineData("UHD", "")]
    [InlineData("HD", "HD")]
    public async Task 启动用的包体_被删时清掉_不是它时不变(string preferred, string expected)
    {
        Record(Version, "UHD", "HD");
        _settings.Set(SettingKeys.LaunchBundle, preferred);

        await Create().RemoveAsync("UHD");

        Assert.Equal(expected, _settings.Get(SettingKeys.LaunchBundle));
    }

    [Fact]
    public async Task 只剩一个包体_或没装这个包体_不删()
    {
        Record(Version, "UHD");
        Assert.Equal(ResourceError.VersionMismatch, (await FailsAsync("UHD")).Error);
        Assert.Equal(ResourceError.VersionMismatch, (await FailsAsync("HD")).Error);
    }

    [Fact]
    public async Task 不是清单的版本_不删()
    {
        Record("3.7.1", "UHD", "HD");

        var error = await FailsAsync("UHD");

        Assert.Equal((ResourceError.VersionMismatch, Version), (error.Error, error.Detail));
    }

    [Fact]
    public async Task 连不上清单服务器_不删()
    {
        Record(Version, "UHD", "HD");
        _index.Index = null;

        Assert.Equal(ResourceError.Network, (await FailsAsync("UHD")).Error);
    }

    [Fact]
    public async Task 游戏在运行_不删()
    {
        Record(Version, "UHD", "HD");
        _gameMonitor.ProcessIds.Add(100);

        Assert.Equal(ResourceError.GameRunning, (await FailsAsync("UHD")).Error);
    }

    [Fact]
    public async Task 正在使用的文件跳过并计数()
    {
        Record(Version, "UHD", "HD");

        UninstallResult result;
        using (new FileStream(GamePath(UhdOnly), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            result = await Create().RemoveAsync("UHD");
        }

        Assert.Equal(new UninstallResult(100, 1), result);
        Assert.Contains("1 个文件", UninstallText.BundleRemoved("极致", result));
    }

    // 资源包名就是清单地址
    private sealed class FakeManifests(Dictionary<string, string[]> files) : IResourceManifestSource
    {
        public Task<IReadOnlyList<ResourceFile>> GetFilesAsync(
            IReadOnlyList<string> cdns, string indexFile, string? md5, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ResourceFile>>(files[indexFile].Select(d => new ResourceFile(d, "00", 100, [])).ToList());

        public Task<PatchManifest> GetPatchAsync(
            IReadOnlyList<string> cdns, string indexFile, string? md5, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
