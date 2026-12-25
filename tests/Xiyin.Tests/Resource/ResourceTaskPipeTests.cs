using Xiyin.Core.Game;
using Xiyin.Core.Resource;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

// 真实的命名管道：后台一端用 ResourceTaskServer，界面一端用 ResourceTaskClient
public sealed class ResourceTaskPipeTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly string _pipeName = "Xiyin.Tests." + Guid.NewGuid().ToString("N");
    private readonly string _game = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly InMemorySettingStore _settings = new();
    private readonly ResourceTaskRunner _runner = new(TimeProvider.System);
    private readonly DownloadDiscarder _discarder;
    private readonly List<(ResourceOperation Operation, string? Target)> _created = [];
    private readonly ResourceTaskServer _server;
    private readonly ResourceTaskClient _client;
    private int _settingsChanged;

    public ResourceTaskPipeTests()
    {
        Directory.CreateDirectory(_game);
        _discarder = new DownloadDiscarder(
            _runner,
            new StagedDownloads(
                new GameInstallStore(new FakeGameLocator(_game), _settings, new ResourceBundleReader()),
                new GameInstallRequests(_settings)),
            new PendingDiscardStore(_settings),
            TimeProvider.System);
        _server = CreateServer();
        _client = new ResourceTaskClient(_pipeName);
    }

    public void Dispose()
    {
        _client.Dispose();
        _server.Dispose();
        _runner.Cancel();
        _discarder.Dispose();
        Directory.Delete(_game, recursive: true);
    }

    private ResourceTaskServer CreateServer() => new(
        _pipeName,
        _runner,
        _discarder,
        (operation, target) =>
        {
            lock (_created)
            {
                _created.Add((operation, target));
            }

            return new ResourceJob(operation, target, RunForeverAsync);
        },
        () => Interlocked.Increment(ref _settingsChanged),
        TimeProvider.System);

    // 下载到 40% 后一直等，直到暂停或取消
    private static async Task RunForeverAsync(ResourceTaskContext context, CancellationToken token)
    {
        context.SetStage(ResourceStage.Downloading, 100);
        context.Transfer.AddDownloaded(40);
        await Task.Delay(System.Threading.Timeout.Infinite, token);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "等待超时");
            await Task.Delay(20);
        }
    }

    private async Task ConnectAsync()
    {
        _server.Start();
        _client.Start();
        await WaitUntilAsync(() => _client.IsConnected);
    }

    [Fact]
    public async Task 开始任务_收到进度()
    {
        await ConnectAsync();

        Assert.True(await _client.StartTaskAsync(ResourceOperation.Update, "3.9.0"));
        await WaitUntilAsync(() => _client.Current is { Stage: ResourceStage.Downloading, Transfer.DoneBytes: 40 });

        var current = _client.Current!;
        Assert.Equal(ResourceOperation.Update, current.Operation);
        Assert.Equal("3.9.0", current.TargetVersion);
        Assert.Equal(ResourceTaskStatus.Running, current.Status);
        Assert.Equal(100, current.Transfer.TotalBytes);
        Assert.Equal(new[] { (ResourceOperation.Update, (string?)"3.9.0") }, _created);
    }

    [Fact]
    public async Task 已有任务在进行_不能再开始()
    {
        await ConnectAsync();
        Assert.True(await _client.StartTaskAsync(ResourceOperation.Repair, null));

        Assert.False(await _client.StartTaskAsync(ResourceOperation.Update, "3.9.0"));
    }

    [Fact]
    public async Task 暂停_继续_取消()
    {
        await ConnectAsync();
        await _client.StartTaskAsync(ResourceOperation.Update, "3.9.0");
        await WaitUntilAsync(() => _client.Current is { Status: ResourceTaskStatus.Running });

        Assert.True(await _client.PauseAsync());
        await WaitUntilAsync(() => _client.Current is { Status: ResourceTaskStatus.Paused });

        Assert.True(await _client.ResumeAsync());
        await WaitUntilAsync(() => _client.Current is { Status: ResourceTaskStatus.Running });

        Assert.True(await _client.CancelAsync());
        await WaitUntilAsync(() => _client.IsConnected && _runner.Current is null && _client.Current is null);
    }

    [Fact]
    public async Task 取消并删除_立即删除后收到通知()
    {
        var folder = DownloadDirectory.ForVersion(_game, "3.9.0");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "a.pak"), "x");
        var store = new PendingDiscardStore(_settings);
        var recorded = 0;
        _discarder.Changed += () => Interlocked.Increment(ref recorded);
        await ConnectAsync();
        await _client.StartTaskAsync(ResourceOperation.Update, "3.9.0");
        await WaitUntilAsync(() => _client.Current is { Status: ResourceTaskStatus.Running });

        Assert.True(await _client.CancelAndDiscardAsync());
        await WaitUntilAsync(() => _client.Current is null && Volatile.Read(ref recorded) == 1);
        Assert.NotNull(store.Get());
        Assert.True(Directory.Exists(folder));

        var changed = 0;
        _client.Changed += () => Interlocked.Increment(ref changed);
        Assert.True(await _client.DeleteDiscardedAsync());
        await WaitUntilAsync(() => Volatile.Read(ref changed) > 0);
        Assert.False(Directory.Exists(folder));
        Assert.Null(store.Get());
    }

    [Fact]
    public async Task 没有暂停的任务_不能继续()
    {
        await ConnectAsync();

        Assert.False(await _client.ResumeAsync());
    }

    [Fact]
    public async Task 改了限速_通知后台重新读取()
    {
        var settings = new ResourceSettings(new InMemorySettingStore());
        using var client = new ResourceTaskClient(_pipeName, settings);
        _server.Start();
        client.Start();
        await WaitUntilAsync(() => client.IsConnected);

        settings.SetSpeedLimit(1_000_000);

        await WaitUntilAsync(() => Volatile.Read(ref _settingsChanged) == 1);
    }

    [Fact]
    public async Task 界面连上时_收到正在进行的任务()
    {
        _runner.Start(new ResourceJob(ResourceOperation.Predownload, "3.9.0", RunForeverAsync));
        await WaitUntilAsync(() => _runner.Current is { Stage: ResourceStage.Downloading });

        await ConnectAsync();

        await WaitUntilAsync(() => _client.Current is { Operation: ResourceOperation.Predownload, Status: ResourceTaskStatus.Running });
    }

    [Fact]
    public async Task 没连上时_指令返回false()
    {
        _client.Start();

        Assert.False(_client.IsConnected);
        Assert.False(await _client.StartTaskAsync(ResourceOperation.Update, "3.9.0"));
    }

    [Fact]
    public async Task 后台退出后_断开_重新启动后自动连上()
    {
        await ConnectAsync();
        await _client.StartTaskAsync(ResourceOperation.Update, "3.9.0");
        await WaitUntilAsync(() => _client.Current is not null);

        _server.Dispose();
        await WaitUntilAsync(() => !_client.IsConnected);
        Assert.Null(_client.Current);

        using var restarted = CreateServer();
        restarted.Start();
        await WaitUntilAsync(() => _client.IsConnected && _client.Current is { Status: ResourceTaskStatus.Running });
    }

    [Fact]
    public async Task 多个界面连接_都收到进度()
    {
        using var second = new ResourceTaskClient(_pipeName);
        await ConnectAsync();
        second.Start();
        await WaitUntilAsync(() => second.IsConnected);

        await _client.StartTaskAsync(ResourceOperation.Repair, null);

        await WaitUntilAsync(() => second.Current is { Operation: ResourceOperation.Repair });
    }
}
