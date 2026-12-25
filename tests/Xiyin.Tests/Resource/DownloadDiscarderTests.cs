using Xiyin.Core.Game;
using Xiyin.Core.Resource;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class DownloadDiscarderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly string _game;
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 25, 2, 28, 0, TimeSpan.Zero));
    private readonly InMemorySettingStore _settings = new();
    private readonly GameInstallRequests _requests;
    private readonly PendingDiscardStore _store;
    private readonly ResourceTaskRunner _runner;
    private readonly DownloadDiscarder _discarder;

    public DownloadDiscarderTests()
    {
        _game = Path.Combine(_root, "Wuthering Waves Game");
        Directory.CreateDirectory(_game);
        _requests = new GameInstallRequests(_settings);
        _store = new PendingDiscardStore(_settings);
        _runner = new ResourceTaskRunner(_time);
        _discarder = CreateDiscarder(_runner);
    }

    public void Dispose()
    {
        _runner.Cancel();
        _discarder.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private DownloadDiscarder CreateDiscarder(ResourceTaskRunner runner) => new(
        runner,
        new StagedDownloads(new GameInstallStore(new FakeGameLocator(_game), _settings, new ResourceBundleReader()), _requests),
        _store,
        _time);

    private string Folder(string version) => DownloadDirectory.ForVersion(_game, version);

    private static void Write(string folder, string name = "a.pak")
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, name), "x");
    }

    // 下载 40 字节后一直等，直到取消
    private static ResourceJob Job(ResourceOperation operation = ResourceOperation.Update, string? target = "4.0.0") =>
        new(operation, target, async (context, token) =>
        {
            context.SetStage(ResourceStage.Downloading, 100);
            context.Transfer.AddDownloaded(40);
            await Task.Delay(Timeout.Infinite, token);
        });

    private async Task StartAsync(ResourceJob job)
    {
        Assert.True(_discarder.StartTask(job));
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (_runner.Current is not { Transfer.DoneBytes: 40 })
        {
            Assert.True(DateTime.UtcNow < deadline, "等待超时");
            await Task.Delay(10);
        }
    }

    private async Task StartAndCancelAsync(ResourceJob job)
    {
        await StartAsync(job);
        await _discarder.CancelAsync();
        Assert.Null(_runner.Current);
    }

    [Fact]
    public async Task 取消后_到时间才删除()
    {
        Write(Folder("4.0.0"));
        await StartAndCancelAsync(Job());

        Assert.Equal(
            new PendingDiscard(ResourceOperation.Update, "4.0.0", Folder("4.0.0"), 40, _time.Now + DownloadDiscarder.Delay),
            _store.Get());

        _time.Now += DownloadDiscarder.Delay - TimeSpan.FromSeconds(1);
        _discarder.Tick();
        Assert.True(Directory.Exists(Folder("4.0.0")));

        _time.Now += TimeSpan.FromSeconds(1);
        _discarder.Tick();
        Assert.False(Directory.Exists(DownloadDirectory.Root(_game)));
        Assert.Null(_store.Get());
    }

    [Theory]
    [InlineData(ResourceOperation.Update)]
    [InlineData(ResourceOperation.Predownload)]
    public async Task 重新开始同一个版本_不再删除(ResourceOperation operation)
    {
        Write(Folder("4.0.0"));
        await StartAndCancelAsync(Job(ResourceOperation.Predownload));

        await StartAsync(Job(operation));

        Assert.Null(_store.Get());
        _time.Now += TimeSpan.FromHours(1);
        _discarder.Tick();
        Assert.True(Directory.Exists(Folder("4.0.0")));
    }

    [Fact]
    public async Task 开始用不到这些文件的任务_照常删除()
    {
        Write(Folder("4.0.0"));
        await StartAndCancelAsync(Job());

        await StartAsync(Job(ResourceOperation.Repair, "3.8.0"));

        _time.Now += DownloadDiscarder.Delay;
        _discarder.Tick();
        Assert.False(Directory.Exists(Folder("4.0.0")));
    }

    [Fact]
    public async Task 只清除任务_不删除()
    {
        Write(Folder("4.0.0"));
        await StartAsync(Job());

        _runner.Cancel();
        await _runner.WaitAsync();
        _discarder.DeleteOnExit();

        Assert.Null(_store.Get());
        Assert.True(Directory.Exists(Folder("4.0.0")));
    }

    [Fact]
    public async Task 没有已下载的文件_不记录()
    {
        Write(Folder("4.0.0"), UpdateJournal.FileName);

        await StartAndCancelAsync(Job());

        Assert.Null(_store.Get());
    }

    [Fact]
    public async Task 已经开始替换游戏文件_不删除()
    {
        Write(Folder("4.0.0"));
        UpdateJournal.Load(Folder("4.0.0"), "3.8.0").MarkDone(UpdateJournal.FilesKey("common"));

        await StartAndCancelAsync(Job());
        _discarder.DeleteOnExit();

        Assert.Null(_store.Get());
        Assert.True(Directory.Exists(Folder("4.0.0")));
    }

    [Fact]
    public async Task 退出时_直接删除()
    {
        Write(Folder("4.0.0"));
        await StartAndCancelAsync(Job());

        _discarder.DeleteOnExit();

        Assert.False(Directory.Exists(Folder("4.0.0")));
        Assert.Null(_store.Get());
    }

    [Fact]
    public async Task 退出时没取消的任务_文件保留()
    {
        Write(Folder("4.0.0"));
        await StartAsync(Job());
        _runner.Pause();
        await _runner.WaitAsync();

        _discarder.DeleteOnExit();

        Assert.True(Directory.Exists(Folder("4.0.0")));
    }

    [Fact]
    public async Task 上次没来得及删_启动后到时间补删()
    {
        Write(Folder("4.0.0"));
        await StartAndCancelAsync(Job());

        using var early = CreateDiscarder(new ResourceTaskRunner(_time));
        early.Start();
        Assert.True(Directory.Exists(Folder("4.0.0")));

        _time.Now += TimeSpan.FromDays(1);
        using var late = CreateDiscarder(new ResourceTaskRunner(_time));
        late.Start();
        Assert.False(Directory.Exists(Folder("4.0.0")));
    }

    [Fact]
    public async Task 立即删除_触发变化()
    {
        Write(Folder("4.0.0"));
        await StartAndCancelAsync(Job());
        var changed = 0;
        _discarder.Changed += () => changed++;

        _discarder.DeleteNow();
        _discarder.DeleteNow();

        Assert.Equal(1, changed);
        Assert.False(Directory.Exists(Folder("4.0.0")));
    }

    [Fact]
    public async Task 又取消另一个任务_先删上一个的()
    {
        Write(Folder("4.0.0"));
        Write(Folder("3.8.0"));
        await StartAndCancelAsync(Job());

        await StartAndCancelAsync(Job(ResourceOperation.Repair, "3.8.0"));

        Assert.False(Directory.Exists(Folder("4.0.0")));
        Assert.True(Directory.Exists(Folder("3.8.0")));
        Assert.Equal(Folder("3.8.0"), _store.Get()!.Folder);
    }

    [Fact]
    public async Task 全新安装_删除后不再保留安装请求()
    {
        var target = Path.Combine(_root, "New", "Wuthering Waves Game");
        _requests.Set(new GameInstallRequest(target, ["UHD"]));
        Write(DownloadDirectory.ForVersion(target, "3.8.0"));

        await StartAndCancelAsync(Job(ResourceOperation.Install, null));
        Assert.Equal(DownloadDirectory.Root(target), _store.Get()!.Folder);
        _discarder.DeleteNow();

        Assert.False(Directory.Exists(DownloadDirectory.Root(target)));
        Assert.Null(_requests.Get());
    }

    [Fact]
    public async Task 追加包体_只删本机版本的_请求保留()
    {
        File.WriteAllText(
            Path.Combine(_game, OfficialRecords.ConfigFileName),
            """{"bundles":{"UHD":{"version":"3.8.0","state":"","resourcePacks":["common","uhd"]}}}""");
        _requests.Set(new GameInstallRequest(_game, ["HD"]));
        Write(Folder("3.8.0"));
        Write(Folder("4.0.0"));

        await StartAndCancelAsync(Job(ResourceOperation.Install, null));
        _discarder.DeleteNow();

        Assert.False(Directory.Exists(Folder("3.8.0")));
        Assert.True(Directory.Exists(Folder("4.0.0")));
        Assert.NotNull(_requests.Get());
    }

    [Fact]
    public void 记录损坏或时间不对()
    {
        Assert.Null(_store.Get());
        _settings.Set(SettingKeys.ResourceDiscard, "{\"operation\":\"Update\"");
        Assert.Null(_store.Get());

        var pending = new PendingDiscard(ResourceOperation.Update, "4.0.0", Folder("4.0.0"), 0, _time.Now.AddHours(5));
        Assert.True(pending.IsDue(_time.Now));
    }
}
