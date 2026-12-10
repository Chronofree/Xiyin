using Microsoft.Data.Sqlite;
using Xiyin.Core.Community;
using Xiyin.Core.Game;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class GameExitRefresherTests : IDisposable
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1795156615);

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly SqliteCommunityAccountStore _accounts;
    private readonly FakeWatcher _watcher = new();
    private readonly FakeRefresher _refresher = new();
    private readonly GameExitRefresher _exit;

    public GameExitRefresherTests()
    {
        Directory.CreateDirectory(_root);
        var database = new XiyinDatabase(Path.Combine(_root, "data.db"));
        _accounts = new SqliteCommunityAccountStore(database, new PlainCredentialProtector());
        _exit = new GameExitRefresher(_watcher, _accounts, _refresher);
        _exit.Start();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private void AddTwoAccounts()
    {
        _accounts.SaveLogin([new CommunityRole("u1", "r1", "a")], new CommunityCredential("t1", "d1"), Now);
        _accounts.SaveLogin([new CommunityRole("u2", "r2", "b")], new CommunityCredential("t2", "d2"), Now.AddMinutes(1));
    }

    [Fact]
    public void 游戏退出_刷新主账号()
    {
        AddTwoAccounts();

        _watcher.Raise(GameEventKind.Stopped);

        Assert.Equal(new[] { "r1" }, _refresher.Requested);
    }

    [Fact]
    public void 其他事件_不刷新()
    {
        AddTwoAccounts();

        _watcher.Raise(GameEventKind.LaunchBegan);
        _watcher.Raise(GameEventKind.Started);
        _watcher.Raise(GameEventKind.LaunchTimedOut);

        Assert.Empty(_refresher.Requested);
    }

    [Fact]
    public async Task 没有账号_不刷新()
    {
        Assert.Null(await _exit.RefreshMainAsync());
        Assert.Empty(_refresher.Requested);
    }

    [Fact]
    public async Task 主账号登录失效_不刷新()
    {
        AddTwoAccounts();
        _accounts.MarkLoginExpired("u1");

        Assert.Null(await _exit.RefreshMainAsync());
        Assert.Empty(_refresher.Requested);
    }

    [Fact]
    public void 重复启动_只订阅一次()
    {
        AddTwoAccounts();
        _exit.Start();

        _watcher.Raise(GameEventKind.Stopped);

        Assert.Single(_refresher.Requested);
    }

    private sealed class FakeWatcher : IGameWatcher
    {
        public GameRunState State => GameRunState.NotRunning;

        public GameSession? Current => null;

        public event EventHandler<GameEvent>? Changed;

        public void Raise(GameEventKind kind) => Changed?.Invoke(this, new GameEvent(kind, null, Now));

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

    private sealed class FakeRefresher : IGameDataRefresher
    {
        public List<string> Requested { get; } = [];

        public event EventHandler<GameDataRefreshEvent>? Changed
        {
            add { }
            remove { }
        }

        public bool IsRefreshing(CommunityAccount account) => false;

        public Task<CommunityResult<GameDataSnapshot>> RefreshAsync(CommunityAccount account)
        {
            Requested.Add(account.RoleId);
            return Task.FromResult(CommunityResult<GameDataSnapshot>.Ok(new GameDataSnapshot(null, null, null, null)));
        }

        public Task<CommunityResult<GameDataSnapshot>?> RefreshIfStaleAsync(CommunityAccount account) =>
            throw new NotSupportedException();
    }
}
