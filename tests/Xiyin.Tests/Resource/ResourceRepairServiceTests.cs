using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Xiyin.Core.Game;
using Xiyin.Core.Resource;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class ResourceRepairServiceTests : IDisposable
{
    private const string Version = "3.8.0";
    private const string BaseUrl = "g/3.8.0/zip/";
    private static readonly string[] Cdns = ["https://a.example/", "https://b.example/"];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly string _game;
    private readonly FakeFileServer _server = new();
    private readonly FakeGameProcessMonitor _gameMonitor = new();
    private readonly FakeOfficialLauncherMonitor _launcher = new();
    private readonly InMemorySettingStore _settings = new();
    private readonly Dictionary<string, byte[]> _contents = [];
    private readonly List<ResourceFile> _common = [];
    private readonly List<ResourceFile> _uhd = [];
    private readonly List<ResourceFile> _hd = [];
    private ResourceBundle[] _installed = [new ResourceBundle("UHD", "uhd", Version)];
    private readonly ResourceTaskContext _context = new(TimeProvider.System, () => { });
    private string _packVersion = Version;

    public ResourceRepairServiceTests()
    {
        _game = Path.Combine(_root, "Wuthering Waves Game");
        Directory.CreateDirectory(_game);

        AddFile(_common, "Client/Binaries/a.dll", 1000, 1);
        AddFile(_common, "Client/Content/b.pak", 1200, 2);
        AddFile(_common, "Client/Content/Paks/c.pak", 3000, 3, chunked: true);
        AddFile(_common, "Wuthering Waves.exe", 500, 4);
        AddFile(_common, "Client/Saved/Resources/x.pak", 100, 5);
        AddFile(_uhd, "Client/Content/UHD/e.pak", 800, 6);
        AddFile(_hd, "Client/Content/HD/h.pak", 700, 7);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void AddFile(List<ResourceFile> pack, string dest, int size, int seed, bool chunked = false)
    {
        var data = new byte[size];
        new Random(seed).NextBytes(data);
        IReadOnlyList<FileChunk> chunks = chunked
            ? [
                new FileChunk(0, 999, Md5(data[..1000])),
                new FileChunk(1000, 1999, Md5(data[1000..2000])),
                new FileChunk(2000, size - 1, Md5(data[2000..])),
            ]
            : [];
        pack.Add(new ResourceFile(dest, Md5(data), size, chunks));
        _contents[dest] = data;
        foreach (var cdn in Cdns)
        {
            _server.Files[ResourceUrls.Build(cdn, BaseUrl, dest)] = data;
        }
    }

    private static string Md5(byte[] data) => Convert.ToHexStringLower(MD5.HashData(data));

    private string GamePath(string dest) => ResourcePaths.Resolve(_game, dest);

    private void WriteLocal(string dest, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(GamePath(dest))!);
        File.WriteAllBytes(GamePath(dest), data);
    }

    // 本机：a、e 正常，b 内容坏了，c 第二块坏了，游戏程序缺失，Saved 下的文件缺失但在白名单里
    private void PrepareDamagedGame()
    {
        WriteLocal("Client/Binaries/a.dll", _contents["Client/Binaries/a.dll"]);
        WriteLocal("Client/Content/UHD/e.pak", _contents["Client/Content/UHD/e.pak"]);

        var b = (byte[])_contents["Client/Content/b.pak"].Clone();
        b[10] ^= 0xFF;
        WriteLocal("Client/Content/b.pak", b);

        var c = (byte[])_contents["Client/Content/Paks/c.pak"].Clone();
        c[1500] ^= 0xFF;
        WriteLocal("Client/Content/Paks/c.pak", c);
    }

    private void PrepareIntactGame()
    {
        foreach (var file in _common.Concat(_uhd).Where(f => !f.Dest.StartsWith("Client/Saved/")))
        {
            WriteLocal(file.Dest, _contents[file.Dest]);
        }
    }

    private ResourcePack Pack(string name, List<ResourceFile> files)
    {
        var indexFile = $"g/{_packVersion}/{name}/indexFile.json";
        var json = JsonSerializer.Serialize(new
        {
            resource = files.Select(f => new
            {
                dest = f.Dest,
                md5 = f.Md5,
                size = f.Size,
                chunkInfos = f.Chunks.Select(c => new { start = c.Start, end = c.End, md5 = c.Md5 }),
            }),
        });
        var bytes = Encoding.UTF8.GetBytes(json);
        foreach (var cdn in Cdns)
        {
            _server.Files[ResourceUrls.Build(cdn, "", indexFile)] = bytes;
        }

        return new ResourcePack(name, _packVersion, indexFile, Md5(bytes), BaseUrl, files.Sum(f => f.Size), files.Sum(f => f.Size), []);
    }

    private ResourceRepairService CreateService(string? gameDirectory = null)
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

        var installs = new GameInstallStore(
            new FakeGameLocator(gameDirectory ?? _game),
            _settings,
            new FakeResourceBundleReader(_installed));
        var http = new HttpClient(_server);
        return new ResourceRepairService(
            installs,
            new FakeIndexSource(index),
            new ResourceManifestSource(http),
            new FileDownloader(http, delay: (_, _) => Task.CompletedTask),
            _gameMonitor,
            _launcher);
    }

    private List<(string Url, System.Net.Http.Headers.RangeHeaderValue? Range)> FileRequests =>
        _server.Requests.Where(r => !r.Url.EndsWith("indexFile.json")).ToList();

    private Task RunAsync(ResourceRepairService service) => service.CreateJob().Run(_context, default);

    [Fact]
    public async Task 只下载坏掉的文件和坏块_替换后全部正确()
    {
        PrepareDamagedGame();

        await RunAsync(CreateService());

        foreach (var dest in new[] { "Client/Binaries/a.dll", "Client/Content/b.pak", "Client/Content/Paks/c.pak", "Wuthering Waves.exe", "Client/Content/UHD/e.pak" })
        {
            Assert.Equal(_contents[dest], File.ReadAllBytes(GamePath(dest)));
        }

        Assert.False(File.Exists(GamePath("Client/Saved/Resources/x.pak")));
        Assert.Equal(3, _context.AffectedFiles);

        var requests = FileRequests;
        Assert.Equal(3, requests.Count);
        Assert.Contains(requests, r => r.Url.EndsWith("/b.pak") && r.Range is null);
        Assert.Contains(requests, r => r.Url.EndsWith("/Wuthering%20Waves.exe"));
        Assert.Equal(1000, requests.Single(r => r.Url.EndsWith("/c.pak")).Range!.Ranges.Single().From);
        Assert.False(Directory.Exists(DownloadDirectory.Root(_game)));
    }

    [Fact]
    public async Task 文件都正常_不下载()
    {
        PrepareIntactGame();

        await RunAsync(CreateService());

        Assert.Equal(0, _context.AffectedFiles);
        Assert.Empty(FileRequests);
        Assert.False(Directory.Exists(DownloadDirectory.Root(_game)));
    }

    [Fact]
    public async Task 下载失败_游戏文件保持原样()
    {
        PrepareDamagedGame();
        var before = File.ReadAllBytes(GamePath("Client/Content/b.pak"));
        var service = CreateService();
        var served = (byte[])_contents["Client/Content/b.pak"].Clone();
        served[0] ^= 0xFF;
        foreach (var cdn in Cdns)
        {
            _server.Files[ResourceUrls.Build(cdn, BaseUrl, "Client/Content/b.pak")] = served;
        }

        var error = await Assert.ThrowsAsync<ResourceTaskException>(() => RunAsync(service));

        Assert.Equal(ResourceError.VerifyFailed, error.Error);
        Assert.Equal("Client/Content/b.pak", error.Detail);
        Assert.Equal(before, File.ReadAllBytes(GamePath("Client/Content/b.pak")));
        Assert.False(File.Exists(GamePath("Wuthering Waves.exe")));
    }

    [Fact]
    public async Task 游戏运行中_不开始()
    {
        _gameMonitor.ProcessIds.Add(100);

        var error = await Assert.ThrowsAsync<ResourceTaskException>(() => RunAsync(CreateService()));

        Assert.Equal(ResourceError.GameRunning, error.Error);
        Assert.Empty(_server.Requests);
    }

    [Fact]
    public async Task 官方启动器在运行_不开始()
    {
        _launcher.Running = true;

        var error = await Assert.ThrowsAsync<ResourceTaskException>(() => RunAsync(CreateService()));

        Assert.Equal(ResourceError.LauncherRunning, error.Error);
    }

    [Fact]
    public async Task 清单已是新版本_提示版本不一致()
    {
        _packVersion = "3.9.0";

        var error = await Assert.ThrowsAsync<ResourceTaskException>(() => RunAsync(CreateService()));

        Assert.Equal(ResourceError.VersionMismatch, error.Error);
        Assert.Equal("3.9.0", error.Detail);
    }

    [Fact]
    public async Task 装了多个包体_一起核对_共用的资源包只请求一次()
    {
        _installed = [new ResourceBundle("UHD", "uhd", Version), new ResourceBundle("HD", "hd", Version)];
        PrepareIntactGame();
        var h = (byte[])_contents["Client/Content/HD/h.pak"].Clone();
        h[5] ^= 0xFF;
        WriteLocal("Client/Content/HD/h.pak", h);

        await RunAsync(CreateService());

        Assert.Equal(_contents["Client/Content/HD/h.pak"], File.ReadAllBytes(GamePath("Client/Content/HD/h.pak")));
        Assert.Equal(1, _context.AffectedFiles);
        Assert.Single(_server.Requests, r => r.Url.EndsWith("common/indexFile.json") && r.Url.StartsWith(Cdns[0]));
    }

    [Fact]
    public async Task 找不到游戏_报错()
    {
        var service = CreateService();
        var missing = new ResourceRepairService(
            new GameInstallStore(new FakeGameLocator(null), _settings, new FakeResourceBundleReader()),
            new FakeIndexSource(null),
            new ResourceManifestSource(new HttpClient(_server)),
            new FileDownloader(new HttpClient(_server)),
            _gameMonitor,
            _launcher);

        var error = await Assert.ThrowsAsync<ResourceTaskException>(() => RunAsync(missing));

        Assert.Equal(ResourceError.GameNotFound, error.Error);
        Assert.Equal(Version, service.CreateJob().TargetVersion);
        Assert.Equal(ResourceOperation.Repair, service.CreateJob().Operation);
    }
}
