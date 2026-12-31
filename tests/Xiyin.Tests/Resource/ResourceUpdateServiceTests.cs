using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Xiyin.Core.Game;
using Xiyin.Core.Resource;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class ResourceUpdateServiceTests : IDisposable
{
    private const string Old = "3.7.1";
    private const string New = "3.8.0";
    private const string CommonZip = "g/3.8.0/common/zip/";
    private const string UhdZip = "g/3.8.0/uhd/zip/";
    private const string PatchBase = "g/3.8.0/common/3.7.1/resources";
    private const string Diff = "3.7.1_3.8.0_group_1_1.krpdiff";
    private static readonly string[] Cdns = ["https://a.example/", "https://b.example/"];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly string _game;
    private readonly DataPaths _paths;
    private readonly FakeFileServer _server = new();
    private readonly FakeGameProcessMonitor _gameMonitor = new();
    private readonly FakeOfficialLauncherMonitor _launcher = new();
    private readonly InMemorySettingStore _settings = new();
    private readonly FakePatchApplier _applier = new();
    private readonly FakeIndexSource _indexSource = new(null);
    private long _freeSpace = long.MaxValue;

    // 旧版本：a 由补丁更新，b 不变，old 要删除；uhd 的 e 没有补丁，按新清单下载
    private readonly byte[] _aOld = Bytes(1000, 1);
    private readonly byte[] _aNew = Bytes(1000, 2);
    private readonly byte[] _b = Bytes(500, 3);
    private readonly byte[] _old = Bytes(300, 4);
    private readonly byte[] _w = Bytes(2500, 5);
    private readonly byte[] _eOld = Bytes(800, 6);
    private readonly byte[] _eNew = Bytes(800, 7);
    private readonly byte[] _diff = Bytes(120, 8);

    private readonly ResourcePack _commonOld;
    private readonly ResourcePack _uhdOld;
    private readonly ResourcePack _commonNew;
    private readonly ResourcePack _uhdNew;

    public ResourceUpdateServiceTests()
    {
        _game = Path.Combine(_root, "Wuthering Waves Game");
        _paths = new DataPaths(Path.Combine(_root, "app"), Path.Combine(_root, "fallback"));
        WriteLocal("Client/a.pak", _aOld);
        WriteLocal("Client/b.pak", _b);
        WriteLocal("Client/old.pak", _old);
        WriteLocal("Client/UHD/e.pak", _eOld);
        WriteLocal(OfficialRecords.ConfigFileName, Encoding.UTF8.GetBytes(
            """{"appId":"10003","version":"","state":"","bundles":{"UHD":{"version":"3.7.1","state":"","resourcePacks":["common","uhd"]}}}"""));

        var aNew = File(_aNew, "Client/a.pak");
        var w = File(_w, "Client/w.pak", chunked: true);
        var eNew = File(_eNew, "Client/UHD/e.pak");
        Serve(CommonZip, aNew.Dest, _aNew);
        Serve(CommonZip, w.Dest, _w);
        Serve(UhdZip, eNew.Dest, _eNew);
        Serve(PatchBase, Diff, _diff);

        var patchJson = JsonSerializer.Serialize(new
        {
            resource = new object[]
            {
                new { dest = Diff, md5 = Md5(_diff), size = _diff.Length },
                FileJson(w, CommonZip),
            },
            deleteFiles = new[] { "Client/old.pak", "Client/a.pak" },
            groupInfos = new[]
            {
                new { dest = Diff, srcFiles = new[] { FileJson(File(_aOld, "Client/a.pak"), null) }, dstFiles = new[] { FileJson(aNew, null) } },
            },

            // 精简模式跳过 w
            tagGroups = new { min = new { exclude_prefixes = new[] { "Client/w.pak" } } },
        });
        var patch = new ResourcePatch(Old, "g/3.8.0/common/patch.json", ServeIndex("g/3.8.0/common/patch.json", patchJson), PatchBase, 3000, 3000, 1000);

        _commonNew = Pack("common", New, CommonZip, [aNew, File(_b, "Client/b.pak"), w], [patch]);
        _uhdNew = Pack("uhd", New, UhdZip, [eNew], []);
        _commonOld = Pack("common", Old, "g/3.7.1/common/zip/", [], []);
        _uhdOld = Pack("uhd", Old, "g/3.7.1/uhd/zip/", [], []);
        _applier.Outputs[Diff] = new() { ["Client/a.pak"] = _aNew };
        _indexSource.Index = Index(Release(_commonNew, _uhdNew), null);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static byte[] Bytes(int size, int seed)
    {
        var data = new byte[size];
        new Random(seed).NextBytes(data);
        return data;
    }

    private static string Md5(byte[] data) => Convert.ToHexStringLower(MD5.HashData(data));

    private static ResourceFile File(byte[] data, string dest, bool chunked = false) =>
        new(dest, Md5(data), data.Length, chunked
            ? [new FileChunk(0, 999, Md5(data[..1000])), new FileChunk(1000, data.Length - 1, Md5(data[1000..]))]
            : []);

    private static object FileJson(ResourceFile file, string? fromFolder) => new
    {
        dest = file.Dest,
        md5 = file.Md5,
        size = file.Size,
        fromFolder,
        chunkInfos = file.Chunks.Select(c => new { start = c.Start, end = c.End, md5 = c.Md5 }),
    };

    private string GamePath(string dest) => ResourcePaths.Resolve(_game, dest);

    private void WriteLocal(string dest, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(GamePath(dest))!);
        System.IO.File.WriteAllBytes(GamePath(dest), data);
    }

    private void Serve(string baseUrl, string dest, byte[] data)
    {
        foreach (var cdn in Cdns)
        {
            _server.Files[ResourceUrls.Build(cdn, baseUrl, dest)] = data;
        }
    }

    private string ServeIndex(string indexFile, string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        Serve("", indexFile, bytes);
        return Md5(bytes);
    }

    private ResourcePack Pack(string name, string version, string baseUrl, List<ResourceFile> files, List<ResourcePatch> patches)
    {
        var indexFile = $"g/{version}/{name}/indexFile.json";
        var json = JsonSerializer.Serialize(new { resource = files.Select(f => FileJson(f, null)) });
        return new ResourcePack(name, version, indexFile, ServeIndex(indexFile, json), baseUrl, files.Sum(f => f.Size), files.Sum(f => f.Size), patches);
    }

    private static ResourceRelease Release(params ResourcePack[] packs) => new(
        packs.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase),
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["UHD"] = ["common", "uhd"],
            ["HD"] = ["common", "hd"],
        });

    private static LauncherIndex Index(ResourceRelease current, ResourceRelease? predownload) =>
        new(Cdns, current, predownload, [], ["Client/Saved/"]);

    private ResourceUpdateService CreateService(IPatchApplier? applier = null, IResourceModeRequests? modes = null)
    {
        var http = new HttpClient(_server);
        return new ResourceUpdateService(
            new GameInstallStore(new FakeGameLocator(_game), _settings, new ResourceBundleReader()),
            _indexSource,
            new ResourceManifestSource(http),
            new FileDownloader(http, delay: (_, _) => Task.CompletedTask),
            applier ?? _applier,
            _gameMonitor,
            _launcher,
            _paths,
            TimeProvider.System,
            _ => _freeSpace,
            modes);
    }

    private static Task UpdateAsync(ResourceUpdateService service) =>
        service.CreateUpdateJob().Run(new ResourceTaskContext(TimeProvider.System, () => { }), default);

    // 记下每次换阶段，以及第一次进入合成时的进度
    private sealed class StageRecorder
    {
        public StageRecorder() => Context = new ResourceTaskContext(TimeProvider.System, OnStageChanged);

        public ResourceTaskContext Context { get; }

        public List<ResourceStage> Stages { get; } = [];

        public (long Total, long Done)? PatchingStart { get; private set; }

        public TransferProgress? PatchingTransfer { get; private set; }

        private void OnStageChanged()
        {
            Stages.Add(Context.Stage);
            if (Context.Stage == ResourceStage.Patching && PatchingStart is null)
            {
                PatchingStart = (Context.Transfer.TotalBytes, Context.Transfer.DoneBytes);
                PatchingTransfer = Context.Transfer;
            }
        }
    }

    private string StagedPatch(string dest) =>
        ResourcePaths.Resolve(Path.Combine(DownloadDirectory.ForVersion(_game, New), "patch", "common"), dest);

    private static Task PredownloadAsync(ResourceUpdateService service) =>
        service.CreatePredownloadJob().Run(new ResourceTaskContext(TimeProvider.System, () => { }), default);

    private List<string> FileRequests =>
        _server.Requests.Select(r => r.Url).Where(u => !u.EndsWith(".json", StringComparison.Ordinal)).ToList();

    private string RecordedVersion() =>
        ResourceBundles.ReadFromGame(_game).Single(b => b.Name == "UHD").Version!;

    private void AssertUpdated()
    {
        Assert.Equal(_aNew, System.IO.File.ReadAllBytes(GamePath("Client/a.pak")));
        Assert.Equal(_b, System.IO.File.ReadAllBytes(GamePath("Client/b.pak")));
        Assert.Equal(_w, System.IO.File.ReadAllBytes(GamePath("Client/w.pak")));
        Assert.Equal(_eNew, System.IO.File.ReadAllBytes(GamePath("Client/UHD/e.pak")));
        Assert.False(System.IO.File.Exists(GamePath("Client/old.pak")));
        Assert.Equal(New, RecordedVersion());
        Assert.False(Directory.Exists(DownloadDirectory.Root(_game)));
    }

    [Fact]
    public async Task 在别处已更新到新版本_不再打补丁()
    {
        var service = CreateService();
        new GameInstallStore(new FakeGameLocator(_game), _settings, new ResourceBundleReader()).Get();
        WriteLocal(OfficialRecords.ConfigFileName, Encoding.UTF8.GetBytes(
            """{"bundles":{"UHD":{"version":"3.8.0","state":"","resourcePacks":["common","uhd"]}}}"""));

        await UpdateAsync(service);

        Assert.Empty(_applier.Calls);
        Assert.Empty(FileRequests);
        Assert.Equal(_aOld, System.IO.File.ReadAllBytes(GamePath("Client/a.pak")));
    }

    [Fact]
    public async Task 用补丁更新_写入版本记录并清理临时目录()
    {
        await UpdateAsync(CreateService());

        AssertUpdated();
        Assert.Equal(new[] { Diff }, _applier.Calls);
        Assert.DoesNotContain(FileRequests, u => u.EndsWith("/a.pak", StringComparison.Ordinal));
        Assert.Contains(FileRequests, u => u.Contains("/zip/Client/w.pak", StringComparison.Ordinal));

        Assert.Equal("""{"packName":"uhd","version":"3.8.0"}""",
            System.IO.File.ReadAllText(Path.Combine(_game, OfficialRecords.PackFolderName, "uhd.json")));
        var local = System.IO.File.ReadAllText(Path.Combine(_game, OfficialRecords.LocalResourcesFileName));
        Assert.Contains("Client/UHD/e.pak", local);
        Assert.Single(Directory.GetDirectories(_paths.OfficialRecordBackupDirectory));
        Assert.Equal(New, GameInstallInfoJson.Parse(_settings.Get(SettingKeys.GameInstallInfo))!.Bundles.Single().Version);
    }

    [Fact]
    public async Task 合成失败_改为下载完整的新文件()
    {
        _applier.Fail = true;

        await UpdateAsync(CreateService());

        AssertUpdated();
        Assert.Contains(FileRequests, u => u.Contains("/zip/Client/a.pak", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 合成结果不对_改为下载完整的新文件()
    {
        _applier.Outputs[Diff]["Client/a.pak"] = _aOld;

        await UpdateAsync(CreateService());

        AssertUpdated();
        Assert.Contains(FileRequests, u => u.Contains("/zip/Client/a.pak", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 合成库未接入时_也能完成更新()
    {
        await UpdateAsync(CreateService(new UnavailablePatchApplier()));

        AssertUpdated();
    }

    [Fact]
    public async Task 预下载只下载补丁_更新时不再重复下载()
    {
        _indexSource.Index = Index(Release(_commonOld, _uhdOld), Release(_commonNew, _uhdNew));

        await PredownloadAsync(CreateService());

        Assert.Equal(_aOld, System.IO.File.ReadAllBytes(GamePath("Client/a.pak")));
        Assert.False(System.IO.File.Exists(GamePath("Client/w.pak")));
        Assert.Equal(Old, RecordedVersion());
        Assert.Empty(_applier.Calls);
        Assert.Contains(FileRequests, u => u.EndsWith(".krpdiff", StringComparison.Ordinal));
        Assert.DoesNotContain(FileRequests, u => u.EndsWith("/e.pak", StringComparison.Ordinal));

        _server.Requests.Clear();
        _indexSource.Index = Index(Release(_commonNew, _uhdNew), null);
        await UpdateAsync(CreateService());

        AssertUpdated();
        Assert.DoesNotContain(FileRequests, u => u.EndsWith(".krpdiff", StringComparison.Ordinal) || u.EndsWith("/w.pak", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 预下载续传_先核对已下载部分_进度从已有字节开始()
    {
        _indexSource.Index = Index(Release(_commonOld, _uhdOld), Release(_commonNew, _uhdNew));
        var partial = (byte[])_w.Clone();
        partial[1500] ^= 0xFF;   // 第二块坏了
        var part = ResourcePaths.Resolve(
            Path.Combine(DownloadDirectory.ForVersion(_game, New), "patch", "common"), "Client/w.pak") + FileDownloader.PartSuffix;
        Directory.CreateDirectory(Path.GetDirectoryName(part)!);
        System.IO.File.WriteAllBytes(part, partial);

        var stages = new List<ResourceStage>();
        ResourceTaskContext? context = null;
        context = new ResourceTaskContext(TimeProvider.System, () => stages.Add(context!.Stage));
        await CreateService().CreatePredownloadJob().Run(context, default);

        Assert.Equal(new[] { ResourceStage.Preparing, ResourceStage.Inspecting, ResourceStage.Downloading }, stages);
        Assert.Equal(_diff.Length + _w.Length, context.Transfer.TotalBytes);
        Assert.Equal(context.Transfer.TotalBytes, context.Transfer.DoneBytes);
        var w = _server.Requests.Where(r => r.Url.EndsWith("/w.pak", StringComparison.Ordinal)).ToList();
        Assert.Equal(1000, w.Single().Range!.Ranges.Single().From);
    }

    [Fact]
    public async Task 精简预下载_跳过精简资源_更新时沿用精简模式()
    {
        _indexSource.Index = Index(Release(_commonOld, _uhdOld), Release(_commonNew, _uhdNew));
        var modes = new ResourceModeRequests(_settings);
        modes.Set(New, ResourceMode.Minimal);

        await PredownloadAsync(CreateService(modes: modes));

        Assert.Contains(FileRequests, u => u.EndsWith(".krpdiff", StringComparison.Ordinal));
        Assert.DoesNotContain(FileRequests, u => u.EndsWith("/w.pak", StringComparison.Ordinal));

        _server.Requests.Clear();
        _indexSource.Index = Index(Release(_commonNew, _uhdNew), null);
        await UpdateAsync(CreateService(modes: modes));

        Assert.Equal(_aNew, System.IO.File.ReadAllBytes(GamePath("Client/a.pak")));
        Assert.Equal(_eNew, System.IO.File.ReadAllBytes(GamePath("Client/UHD/e.pak")));
        Assert.False(System.IO.File.Exists(GamePath("Client/w.pak")));
        Assert.False(System.IO.File.Exists(GamePath("Client/old.pak")));
        Assert.Equal(New, RecordedVersion());
        Assert.DoesNotContain(FileRequests, u => u.EndsWith("/w.pak", StringComparison.Ordinal) || u.EndsWith(".krpdiff", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 界面没选模式_沿用上一次的()
    {
        var modes = new ResourceModeRequests(_settings);
        modes.Remember(ResourceMode.Minimal);

        await UpdateAsync(CreateService(modes: modes));

        Assert.Equal(New, RecordedVersion());
        Assert.DoesNotContain(FileRequests, u => u.EndsWith("/w.pak", StringComparison.Ordinal));
        Assert.Equal(ResourceMode.Minimal, modes.Last);
    }

    [Fact]
    public async Task 界面刚选的模式优先于进度记录()
    {
        var staging = DownloadDirectory.ForVersion(_game, New);
        UpdateJournal.Load(staging, Old).SetMode(ResourceMode.Minimal);
        var modes = new ResourceModeRequests(_settings);
        modes.Set(New, ResourceMode.Full);

        await UpdateAsync(CreateService(modes: modes));

        AssertUpdated();
        Assert.Contains(FileRequests, u => u.Contains("/zip/Client/w.pak", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 中途失败后继续_已完成的组不再合成()
    {
        var served = (byte[])_eNew.Clone();
        served[0] ^= 0xFF;
        Serve(UhdZip, "Client/UHD/e.pak", served);

        await Assert.ThrowsAsync<ResourceTaskException>(() => UpdateAsync(CreateService()));

        // 已放好的组留在游戏目录，版本记录还是旧的
        Assert.Equal(_aNew, System.IO.File.ReadAllBytes(GamePath("Client/a.pak")));
        Assert.Equal(Old, RecordedVersion());

        Serve(UhdZip, "Client/UHD/e.pak", _eNew);
        _server.Requests.Clear();
        await UpdateAsync(CreateService());

        AssertUpdated();
        Assert.Equal(new[] { Diff }, _applier.Calls);
        Assert.DoesNotContain(FileRequests, u => u.EndsWith(".krpdiff", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 空间不够_开始前报错()
    {
        _freeSpace = 100;

        var error = await Assert.ThrowsAsync<ResourceTaskException>(() => UpdateAsync(CreateService()));

        Assert.Equal(ResourceError.DiskFull, error.Error);
        Assert.Equal((_diff.Length + _w.Length + Math.Max(_aNew.Length, 800)).ToString(), error.Detail);
        Assert.Empty(FileRequests);
        Assert.Equal(_aOld, System.IO.File.ReadAllBytes(GamePath("Client/a.pak")));
    }

    [Fact]
    public async Task 游戏运行中_不能更新_可以预下载()
    {
        _gameMonitor.ProcessIds.Add(100);

        var error = await Assert.ThrowsAsync<ResourceTaskException>(() => UpdateAsync(CreateService()));
        Assert.Equal(ResourceError.GameRunning, error.Error);
        Assert.Empty(_server.Requests);

        _indexSource.Index = Index(Release(_commonOld, _uhdOld), Release(_commonNew, _uhdNew));
        await PredownloadAsync(CreateService());
        Assert.Contains(FileRequests, u => u.EndsWith(".krpdiff", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 已是最新版本_什么都不做()
    {
        WriteLocal(OfficialRecords.ConfigFileName, Encoding.UTF8.GetBytes(
            """{"bundles":{"UHD":{"version":"3.8.0","resourcePacks":["common","uhd"]}}}"""));

        await UpdateAsync(CreateService());

        Assert.Empty(_server.Requests);
        Assert.Equal(_aOld, System.IO.File.ReadAllBytes(GamePath("Client/a.pak")));
    }

    [Fact]
    public async Task 装了多个包体_一起更新_每个包体都写新版本()
    {
        const string hdZip = "g/3.8.0/hd/zip/";
        var hOld = Bytes(600, 9);
        var hNew = Bytes(600, 10);
        WriteLocal("Client/HD/h.pak", hOld);
        WriteLocal(OfficialRecords.ConfigFileName, Encoding.UTF8.GetBytes(
            """{"appId":"10003","version":"","state":"","bundles":{"UHD":{"version":"3.7.1","state":"","resourcePacks":["common","uhd"]},"HD":{"version":"3.7.1","state":"","resourcePacks":["common","hd"]}}}"""));
        Serve(hdZip, "Client/HD/h.pak", hNew);
        var hd = Pack("hd", New, hdZip, [File(hNew, "Client/HD/h.pak")], []);
        _indexSource.Index = Index(Release(_commonNew, _uhdNew, hd), null);

        await UpdateAsync(CreateService());

        AssertUpdated();
        Assert.Equal(hNew, System.IO.File.ReadAllBytes(GamePath("Client/HD/h.pak")));
        Assert.Equal(New, ResourceBundles.ReadFromGame(_game).Single(b => b.Name == "HD").Version);
        Assert.True(System.IO.File.Exists(Path.Combine(_game, OfficialRecords.PackFolderName, "hd.json")));
        Assert.Contains("Client/HD/h.pak", System.IO.File.ReadAllText(Path.Combine(_game, OfficialRecords.LocalResourcesFileName)));

        // 共用的资源包只合成一次
        Assert.Equal(new[] { Diff }, _applier.Calls);
    }

    [Fact]
    public void 任务带上目标版本()
    {
        var job = CreateService().CreatePredownloadJob(New);

        Assert.Equal(ResourceOperation.Predownload, job.Operation);
        Assert.Equal(New, job.TargetVersion);
    }

    [Fact]
    public async Task 合成失败_改为下载时阶段显示下载_计入同一个进度()
    {
        _applier.Fail = true;
        var recorder = new StageRecorder();

        await CreateService().CreateUpdateJob().Run(recorder.Context, default);

        AssertUpdated();
        var patching = recorder.Stages.IndexOf(ResourceStage.Patching);
        Assert.Equal(ResourceStage.Downloading, recorder.Stages[patching + 1]);

        // 合成和替换共用一个进度：a 那一组 + 整个替换的 w
        var transfer = recorder.PatchingTransfer!;
        Assert.Equal(_aNew.Length + _w.Length, transfer.TotalBytes);
        Assert.Equal(transfer.TotalBytes, transfer.DoneBytes);
    }

    [Fact]
    public async Task 合成失败后中断_继续时直接下载_不再合成()
    {
        _applier.Fail = true;
        var broken = (byte[])_aNew.Clone();
        broken[0] ^= 0xFF;
        Serve(CommonZip, "Client/a.pak", broken);

        await Assert.ThrowsAsync<ResourceTaskException>(() => UpdateAsync(CreateService()));
        Assert.Equal(new[] { Diff }, _applier.Calls);

        Serve(CommonZip, "Client/a.pak", _aNew);
        _applier.Fail = false;
        _server.Requests.Clear();
        await UpdateAsync(CreateService());

        AssertUpdated();
        Assert.Equal(new[] { Diff }, _applier.Calls);
        Assert.DoesNotContain(FileRequests, u => u.EndsWith(".krpdiff", StringComparison.Ordinal));
    }

    [Fact]
    public async Task 以前下载的补丁没核对过_内容不对_重新下载()
    {
        var wrong = (byte[])_diff.Clone();
        wrong[0] ^= 0xFF;
        Directory.CreateDirectory(Path.GetDirectoryName(StagedPatch(Diff))!);
        System.IO.File.WriteAllBytes(StagedPatch(Diff), wrong);

        await UpdateAsync(CreateService());

        AssertUpdated();
        Assert.Contains(FileRequests, u => u.EndsWith(Diff, StringComparison.Ordinal));
    }

    [Fact]
    public async Task 以前下载的补丁没核对过_内容对_不再下载()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StagedPatch(Diff))!);
        System.IO.File.WriteAllBytes(StagedPatch(Diff), _diff);

        await UpdateAsync(CreateService());

        AssertUpdated();
        Assert.DoesNotContain(FileRequests, u => u.EndsWith(Diff, StringComparison.Ordinal));
    }

    [Fact]
    public async Task 继续时读不到清单_沿用之前读到的清单()
    {
        var served = (byte[])_eNew.Clone();
        served[0] ^= 0xFF;
        Serve(UhdZip, "Client/UHD/e.pak", served);
        var service = CreateService();
        await Assert.ThrowsAsync<ResourceTaskException>(() => UpdateAsync(service));

        Serve(UhdZip, "Client/UHD/e.pak", _eNew);
        _indexSource.Index = null;
        await UpdateAsync(service);

        AssertUpdated();
    }

    [Fact]
    public async Task 继续时合成进度从已完成的部分算起()
    {
        var served = (byte[])_eNew.Clone();
        served[0] ^= 0xFF;
        Serve(UhdZip, "Client/UHD/e.pak", served);
        await Assert.ThrowsAsync<ResourceTaskException>(() => UpdateAsync(CreateService()));

        Serve(UhdZip, "Client/UHD/e.pak", _eNew);
        var recorder = new StageRecorder();
        await CreateService().CreateUpdateJob().Run(recorder.Context, default);

        AssertUpdated();
        long total = _aNew.Length + _w.Length;
        Assert.Equal<(long, long)?>((total, total), recorder.PatchingStart);
    }
}
