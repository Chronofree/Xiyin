using Xiyin.Core.Gacha;
using Xiyin.Core.Game;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Gacha;

public sealed class GachaUpdaterTests
{
    private const string GameDirectory = @"D:\Games\Wuthering Waves Game";

    private static readonly GachaLink LogLink = GachaSamples.Link;
    private static readonly GachaLink SavedLink = GachaSamples.Link with { Url = "saved-link", PlayerId = "200000002" };
    private static readonly GachaLink ManualLink = GachaSamples.Link with { Url = "manual-link" };

    private readonly FakeGameLocator _locator = new(GameDirectory);
    private readonly FakeLogReader _log = new();
    private readonly FakeSyncService _sync = new();
    private readonly FakeWatcher _watcher = new();
    private readonly GachaUpdater _updater;

    public GachaUpdaterTests()
    {
        _updater = new GachaUpdater(_locator, _log, _sync, _watcher);
    }

    [Fact]
    public async Task 日志里有链接_用它拉取_有新增算已更新()
    {
        _log.Result = new GachaLinkResult(GachaLinkStatus.Found, LogLink);
        _sync.Results[LogLink.Url] = Ok(added: 11, (1, 10), (3, 1));

        var outcome = await _updater.UpdateAsync();

        Assert.Equal(GachaUpdateKind.Updated, outcome.Kind);
        Assert.Equal(GachaLinkSource.Log, outcome.Source);
        Assert.Equal(11, outcome.Sync?.Added);
        Assert.Equal(new[] { LogLink }, _sync.Used);
        Assert.Equal(GameDirectory, _log.LastDirectory);
    }

    [Fact]
    public async Task 拉到了记录但没有新增_已是最新()
    {
        _log.Result = new GachaLinkResult(GachaLinkStatus.Found, LogLink);
        _sync.Results[LogLink.Url] = Ok(added: 0, (1, 10));

        Assert.Equal(GachaUpdateKind.UpToDate, (await _updater.UpdateAsync()).Kind);
    }

    [Fact]
    public async Task 一条记录都没拉到_没有记录()
    {
        _log.Result = new GachaLinkResult(GachaLinkStatus.Found, LogLink);

        Assert.Equal(GachaUpdateKind.NoRecords, (await _updater.UpdateAsync()).Kind);
    }

    [Theory]
    [InlineData(GachaLinkStatus.LinkNotFound, GachaUpdateKind.NeedOpenRecord)]
    [InlineData(GachaLinkStatus.LogNotFound, GachaUpdateKind.NeedOpenRecord)]
    [InlineData(GachaLinkStatus.LoggingDisabled, GachaUpdateKind.LoggingDisabled)]
    [InlineData(GachaLinkStatus.LogUnreadable, GachaUpdateKind.LogUnreadable)]
    public async Task 日志里没有链接_也没有保存的链接_按日志状态提示(GachaLinkStatus status, GachaUpdateKind expected)
    {
        _log.Result = new GachaLinkResult(status);

        var outcome = await _updater.UpdateAsync();

        Assert.Equal(expected, outcome.Kind);
        Assert.False(outcome.SavedLinkExpired);
        Assert.Empty(_sync.Used);
    }

    [Fact]
    public async Task 找不到游戏目录_不读日志()
    {
        _locator.Directory = null;

        var outcome = await _updater.UpdateAsync();

        Assert.Equal(GachaUpdateKind.NoGameDirectory, outcome.Kind);
        Assert.Null(_log.LastDirectory);
    }

    [Fact]
    public async Task 日志里没有链接_用保存的链接()
    {
        _sync.Saved = SavedLink;
        _sync.Results[SavedLink.Url] = Ok(added: 5, (1, 5));

        var outcome = await _updater.UpdateAsync();

        Assert.Equal(GachaUpdateKind.Updated, outcome.Kind);
        Assert.Equal(GachaLinkSource.Saved, outcome.Source);
        Assert.Equal(new[] { SavedLink }, _sync.Used);
    }

    [Fact]
    public async Task 找不到游戏目录_也会用保存的链接()
    {
        _locator.Directory = null;
        _sync.Saved = SavedLink;
        _sync.Results[SavedLink.Url] = Ok(added: 5, (1, 5));

        Assert.Equal(GachaUpdateKind.Updated, (await _updater.UpdateAsync()).Kind);
    }

    [Fact]
    public async Task 保存的链接被服务器拒绝_改为提示日志的问题并标记过期()
    {
        _log.Result = new GachaLinkResult(GachaLinkStatus.LoggingDisabled);
        _sync.Saved = SavedLink;
        _sync.Results[SavedLink.Url] = Failed(3, GachaApiStatus.ServerError);

        var outcome = await _updater.UpdateAsync();

        Assert.Equal(GachaUpdateKind.LoggingDisabled, outcome.Kind);
        Assert.Equal(GachaLinkSource.Saved, outcome.Source);
        Assert.True(outcome.SavedLinkExpired);
    }

    [Fact]
    public async Task 保存的链接超时_照实报告()
    {
        _sync.Saved = SavedLink;
        _sync.Results[SavedLink.Url] = Failed(2, GachaApiStatus.Timeout);

        var outcome = await _updater.UpdateAsync();

        Assert.Equal(GachaUpdateKind.SyncFailed, outcome.Kind);
        Assert.Equal(GachaLinkSource.Saved, outcome.Source);
        Assert.False(outcome.SavedLinkExpired);
    }

    [Fact]
    public async Task 日志链接失败_不再试保存的链接()
    {
        _log.Result = new GachaLinkResult(GachaLinkStatus.Found, LogLink);
        _sync.Saved = SavedLink;
        _sync.Results[LogLink.Url] = Failed(1, GachaApiStatus.ServerError);

        var outcome = await _updater.UpdateAsync();

        Assert.Equal(GachaUpdateKind.SyncFailed, outcome.Kind);
        Assert.Equal(GachaLinkSource.Log, outcome.Source);
        Assert.Equal(new[] { LogLink }, _sync.Used);
    }

    [Fact]
    public async Task 手动链接_不读日志()
    {
        _sync.Results[ManualLink.Url] = Ok(added: 1, (1, 1));

        var outcome = await _updater.UpdateAsync(ManualLink);

        Assert.Equal(GachaUpdateKind.Updated, outcome.Kind);
        Assert.Equal(GachaLinkSource.Manual, outcome.Source);
        Assert.Null(_log.LastDirectory);
    }

    [Fact]
    public async Task 进度_开始时为null_拉取时0到13_结束后不在运行()
    {
        _log.Result = new GachaLinkResult(GachaLinkStatus.Found, LogLink);
        var seen = new List<(bool Running, int? Completed)>();
        _updater.StateChanged += (_, _) => seen.Add((_updater.IsRunning, _updater.CompletedPools));

        await _updater.UpdateAsync();

        Assert.Equal((true, (int?)null), seen[0]);
        Assert.Equal(Enumerable.Range(0, 14).Select(i => (int?)i), seen.Skip(1).Take(14).Select(s => s.Completed));
        Assert.False(seen[^1].Running);
        Assert.False(_updater.IsRunning);
    }

    [Fact]
    public async Task 运行中再调用_返回同一个任务_只拉一次()
    {
        _log.Result = new GachaLinkResult(GachaLinkStatus.Found, LogLink);
        _sync.Gate = new TaskCompletionSource();

        var first = _updater.UpdateAsync();
        var second = _updater.UpdateAsync();

        Assert.Same(first, second);
        Assert.True(_updater.IsRunning);

        _sync.Gate.SetResult();
        await first.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Single(_sync.Used);
        Assert.False(_updater.IsRunning);
    }

    [Fact]
    public async Task 结果只能取走一次()
    {
        await _updater.UpdateAsync();

        Assert.NotNull(_updater.TakeOutcome());
        Assert.Null(_updater.TakeOutcome());
    }

    [Fact]
    public async Task 拉取时出异常_返回出错_不再运行()
    {
        _log.Result = new GachaLinkResult(GachaLinkStatus.Found, LogLink);
        _sync.Error = new InvalidOperationException("数据库被锁住");

        var outcome = await _updater.UpdateAsync();

        Assert.Equal(GachaUpdateKind.Failed, outcome.Kind);
        Assert.Equal("数据库被锁住", outcome.Error);
        Assert.False(_updater.IsRunning);
    }

    [Theory]
    [InlineData(GameRunState.Running)]
    [InlineData(GameRunState.Launching)]
    public void 开启日志_游戏在运行或启动中_不改文件(GameRunState state)
    {
        _watcher.State = state;

        Assert.Equal(LoggingEnableKind.GameRunning, _updater.EnableLogging().Kind);
        Assert.Equal(0, _log.EnableCalls);
    }

    [Fact]
    public void 开启日志_成功_返回备份路径()
    {
        _log.Backup = GameDirectory + @"\Engine.ini.xiyin-20261117-170000.bak";

        var outcome = _updater.EnableLogging();

        Assert.Equal(LoggingEnableKind.Enabled, outcome.Kind);
        Assert.Equal(_log.Backup, outcome.BackupPath);
    }

    [Fact]
    public void 开启日志_本来就开着()
    {
        Assert.Equal(LoggingEnableKind.AlreadyEnabled, _updater.EnableLogging().Kind);
    }

    [Fact]
    public void 开启日志_写入失败_带上原因()
    {
        _log.EnableError = new UnauthorizedAccessException("拒绝访问");

        var outcome = _updater.EnableLogging();

        Assert.Equal(LoggingEnableKind.Failed, outcome.Kind);
        Assert.Equal("拒绝访问", outcome.Error);
    }

    [Fact]
    public void 开启日志_找不到游戏目录()
    {
        _locator.Directory = null;

        Assert.Equal(LoggingEnableKind.NoGameDirectory, _updater.EnableLogging().Kind);
        Assert.Equal(0, _log.EnableCalls);
    }

    private static GachaSyncResult Ok(int added, params (int Pool, int Count)[] fetched)
    {
        var all = Enumerable.Range(1, 13).ToDictionary(p => p, _ => 0);
        foreach (var (pool, count) in fetched)
        {
            all[pool] = count;
        }

        return new GachaSyncResult(true, "100000001", added, all);
    }

    private static GachaSyncResult Failed(int pool, GachaApiStatus status) =>
        new(false, "100000001", 0, new Dictionary<int, int>(), pool, GachaApiResult.Fail(status, -1, "链接已失效"));

    private sealed class FakeLogReader : IGachaLogReader
    {
        public GachaLinkResult Result { get; set; } = new(GachaLinkStatus.LinkNotFound);

        public string? LastDirectory { get; private set; }

        public string? Backup { get; set; }

        public Exception? EnableError { get; set; }

        public int EnableCalls { get; private set; }

        public GachaLinkResult FindLink(string gameDirectory)
        {
            LastDirectory = gameDirectory;
            return Result;
        }

        public bool IsLoggingDisabled(string gameDirectory) => Result.Status == GachaLinkStatus.LoggingDisabled;

        public string? EnableLogging(string gameDirectory)
        {
            EnableCalls++;
            if (EnableError is not null)
            {
                throw EnableError;
            }

            return Backup;
        }
    }

    private sealed class FakeSyncService : IGachaSyncService
    {
        public Dictionary<string, GachaSyncResult> Results { get; } = [];

        public List<GachaLink> Used { get; } = [];

        public GachaLink? Saved { get; set; }

        public TaskCompletionSource? Gate { get; set; }

        public Exception? Error { get; set; }

        public GachaLink? GetSavedLink() => Saved;

        public async Task<GachaSyncResult> SyncAsync(GachaLink link, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
        {
            Used.Add(link);
            if (Gate is not null)
            {
                await Gate.Task;
            }

            if (Error is not null)
            {
                throw Error;
            }

            var result = Results.GetValueOrDefault(link.Url) ?? Ok(added: 0);
            var last = result.Succeeded ? 13 : result.FailedPoolType ?? 0;
            for (var pool = 1; pool <= last; pool++)
            {
                progress?.Report(pool);
            }

            return result;
        }
    }

    private sealed class FakeWatcher : IGameWatcher
    {
        public GameRunState State { get; set; } = GameRunState.NotRunning;

        public GameSession? Current => null;

        public event EventHandler<GameEvent>? Changed
        {
            add { }
            remove { }
        }

        public void Start()
        {
        }

        public bool BeginLaunch() => true;

        public void CancelLaunch()
        {
        }

        public void RefreshNow()
        {
        }
    }
}