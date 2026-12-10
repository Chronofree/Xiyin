using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Xiyin.Core.Game;
using Xiyin.Core.Resource;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class GameInstallServiceTests : IDisposable
{
    private const string Version = "3.8.0";
    private const string BaseUrl = "g/3.8.0/zip/";
    private static readonly string[] Cdns = ["https://a.example/", "https://b.example/"];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly string _game;
    private readonly DataPaths _paths;
    private readonly FakeFileServer _server = new();
    private readonly FakeGameProcessMonitor _gameMonitor = new();
    private readonly FakeOfficialLauncherMonitor _launcher = new();
    private readonly InMemorySettingStore _settings = new();
    private readonly GameInstallRequests _requests;
    private readonly Dictionary<string, byte[]> _contents = [];
    private readonly List<ResourceFile> _common = [];
    private readonly List<ResourceFile> _uhd = [];
    private readonly List<ResourceFile> _hd = [];
    private readonly ResourceTaskContext _context = new(TimeProvider.System, () => { });
    private long? _free;

    public GameInstallServiceTests()
    {
        _game = Path.Combine(_root, "Games", "Wuthering Waves Game");
        var app = Path.Combine(_root, "app");
        Directory.CreateDirectory(app);
        _paths = new DataPaths(app, Path.Combine(_root, "fallback"));
        _requests = new GameInstallRequests(_settings);

        AddFile(_common, "Client/Binaries/a.dll", 1000, 1);
        AddFile(_common, "Wuthering Waves.exe", 500, 2);
        AddFile(_common, "Client/Saved/Resources/x.pak", 100, 3);
        AddFile(_uhd, "Client/Content/UHD/e.pak", 800, 4);
        AddFile(_hd, "Client/Content/HD/h.pak", 700, 5);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void AddFile(List<ResourceFile> pack, string dest, int size, int seed)
    {
        var data = new byte[size];
        new Random(seed).NextBytes(data);
        pack.Add(new ResourceFile(dest, Md5(data), size, []));
        _contents[dest] = data;
        foreach (var cdn in Cdns)
        {
            _server.Files[ResourceUrls.Build(cdn, BaseUrl, dest)] = data;
        }
    }

    private static string Md5(byte[] data) => Convert.ToHexStringLower(MD5.HashData(data));

    private string GamePath(string dest) => ResourcePaths.Resolve(_game, dest);

    private ResourcePack Pack(string name, List<ResourceFile> files)
    {
        var indexFile = $"g/{Version}/{name}/indexFile.json";
        var json = JsonSerializer.Serialize(new
        {
            resource = files.Select(f => new { dest = f.Dest, md5 = f.Md5, size = f.Size }),
        });
        var bytes = Encoding.UTF8.GetBytes(json);
        foreach (var cdn in Cdns)
        {
            _server.Files[ResourceUrls.Build(cdn, "", indexFile)] = bytes;
        }

        return new ResourcePack(name, Version, indexFile, Md5(bytes), BaseUrl, files.Sum(f => f.Size), files.Sum(f => f.Size), []);
    }

    private GameInstallService CreateService()
    {
        var packs = new Dictionary<string, ResourcePack>(StringComparer.OrdinalIgnoreCase)
        {
            ["common"] = Pack("common", _common),
            ["uhd"] = Pack("uhd", _uhd),
            ["hd"] = Pack("hd", _hd),
        };
        var bundles = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["UHD"] = ["common", "uhd"],
            ["HD"] = ["common", "hd"],
        };
        var index = new LauncherIndex(Cdns, new ResourceRelease(packs, bundles), null, [], ["Client/Saved/"]);
        var http = new HttpClient(_server);
        return new GameInstallService(
            _requests,
            new GameInstallStore(new FakeGameLocator(_game), _settings, new ResourceBundleReader()),
            _settings,
            new FakeIndexSource(index),
            new ResourceManifestSource(http),
            new FileDownloader(http, delay: (_, _) => Task.CompletedTask),
            _gameMonitor,
            _launcher,
            _paths,
            TimeProvider.System,
            _ => _free);
    }

    private List<string> FileRequests =>
        _server.Requests.Where(r => !r.Url.EndsWith("indexFile.json")).Select(r => r.Url).ToList();

    private Task RunAsync() => CreateService().CreateJob().Run(_context, default);

    // 本机已装好极致包体
    private void PrepareUhdInstall(string version = Version)
    {
        foreach (var file in _common.Concat(_uhd))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(GamePath(file.Dest))!);
            File.WriteAllBytes(GamePath(file.Dest), _contents[file.Dest]);
        }

        OfficialRecords.Write(_game, "UHD", version, ["common", "uhd"], [.. _common, .. _uhd], _paths.OfficialRecordBackupDirectory, DateTimeOffset.Now);
    }

    [Fact]
    public async Task 装到空文件夹_全部下载_写记录_设为游戏目录()
    {
        _requests.Set(new GameInstallRequest(_game, ["UHD"]));

        await RunAsync();

        foreach (var file in _common.Concat(_uhd))
        {
            Assert.Equal(_contents[file.Dest], File.ReadAllBytes(GamePath(file.Dest)));
        }

        Assert.False(File.Exists(GamePath("Client/Content/HD/h.pak")));
        var bundle = Assert.Single(ResourceBundles.ReadFromGame(_game));
        Assert.Equal("UHD", bundle.Name);
        Assert.Equal(Version, bundle.Version);
        Assert.True(File.Exists(Path.Combine(_game, OfficialRecords.LocalResourcesFileName)));
        Assert.Equal(_game, _settings.Get(SettingKeys.GameDirectory));
        Assert.Null(_requests.Get());
        Assert.False(Directory.Exists(DownloadDirectory.Root(_game)));
    }

    [Fact]
    public async Task 追加包体_只下载独有的文件_记录里两个包体都有()
    {
        PrepareUhdInstall();
        _requests.Set(new GameInstallRequest(_game, ["HD"]));

        await RunAsync();

        Assert.EndsWith("/h.pak", Assert.Single(FileRequests));
        Assert.Equal(_contents["Client/Content/HD/h.pak"], File.ReadAllBytes(GamePath("Client/Content/HD/h.pak")));
        var bundles = ResourceBundles.ReadFromGame(_game);
        Assert.Equal(new[] { "HD", "UHD" }, bundles.Select(b => b.Name).Order());
        Assert.All(bundles, b => Assert.Equal(Version, b.Version));
    }

    [Fact]
    public async Task 空间不够_不开始下载()
    {
        _free = 100;
        _requests.Set(new GameInstallRequest(_game, ["UHD"]));

        var error = await Assert.ThrowsAsync<ResourceTaskException>(RunAsync);

        Assert.Equal(ResourceError.DiskFull, error.Error);
        Assert.Equal("2400", error.Detail);
        Assert.Empty(FileRequests);
    }

    [Fact]
    public async Task 已安装的版本比清单旧_要先更新()
    {
        PrepareUhdInstall("3.7.1");
        _requests.Set(new GameInstallRequest(_game, ["HD"]));

        var error = await Assert.ThrowsAsync<ResourceTaskException>(RunAsync);

        Assert.Equal(ResourceError.VersionMismatch, error.Error);
        Assert.Equal(Version, error.Detail);
        Assert.Empty(FileRequests);
    }

    [Fact]
    public async Task 追加时游戏在运行_不开始()
    {
        PrepareUhdInstall();
        _gameMonitor.ProcessIds.Add(100);
        _requests.Set(new GameInstallRequest(_game, ["HD"]));

        var error = await Assert.ThrowsAsync<ResourceTaskException>(RunAsync);

        Assert.Equal(ResourceError.GameRunning, error.Error);
    }

    [Fact]
    public async Task 没有安装请求_报错()
    {
        var error = await Assert.ThrowsAsync<ResourceTaskException>(RunAsync);

        Assert.Equal(ResourceError.GameNotFound, error.Error);
    }
}
