using Xiyin.Core.Community;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class GameDataRefresherTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1795156615);
    private static readonly CommunityAccount AccountA = new(1, "u1", "r1", "a", true, true, false, Now);
    private static readonly CommunityAccount AccountB = new(2, "u2", "r2", "b", false, true, false, Now);
    private static readonly GameDataSnapshot Empty = new(null, null, null, null);

    private readonly FakeDataService _data = new();
    private readonly GameDataRefresher _refresher;
    private readonly List<GameDataRefreshEvent> _events = [];

    public GameDataRefresherTests()
    {
        _refresher = new GameDataRefresher(_data, new ManualTimeProvider(Now));
        _refresher.Changed += (_, e) =>
        {
            lock (_events)
            {
                _events.Add(e);
            }
        };
    }

    [Fact]
    public async Task 同一角色同时刷新_只请求一次_共用结果()
    {
        var first = _refresher.RefreshAsync(AccountA);
        var second = _refresher.RefreshAsync(AccountA);

        Assert.Same(first, second);
        Assert.True(_refresher.IsRefreshing(AccountA));

        _data.Complete(CommunityResult<GameDataSnapshot>.Ok(Empty));
        var result = await first;

        Assert.True(result.IsSuccess);
        Assert.Equal(1, _data.Calls);
        Assert.False(_refresher.IsRefreshing(AccountA));
    }

    [Fact]
    public async Task 完成后再刷新_重新请求()
    {
        _data.Complete(CommunityResult<GameDataSnapshot>.Ok(Empty));
        await _refresher.RefreshAsync(AccountA);

        _data.Reset();
        _data.Complete(CommunityResult<GameDataSnapshot>.Ok(Empty));
        await _refresher.RefreshAsync(AccountA);

        Assert.Equal(2, _data.Calls);
    }

    [Fact]
    public async Task 不同角色各自请求()
    {
        _data.Complete(CommunityResult<GameDataSnapshot>.Ok(Empty));

        await Task.WhenAll(_refresher.RefreshAsync(AccountA), _refresher.RefreshAsync(AccountB));

        Assert.Equal(2, _data.Calls);
    }

    [Fact]
    public async Task 事件_开始和结束各一次()
    {
        var task = _refresher.RefreshAsync(AccountA);
        _data.Complete(CommunityResult<GameDataSnapshot>.Fail(CommunityApiStatus.Timeout));
        await task;

        Assert.Equal(2, _events.Count);
        Assert.Equal("u1/r1", _events[0].AccountKey);
        Assert.Null(_events[0].Result);
        Assert.Equal(CommunityApiStatus.Timeout, _events[1].Result!.Status);
    }

    [Fact]
    public async Task 出现异常_返回失败_不再算正在刷新()
    {
        _data.Throw = true;

        var result = await _refresher.RefreshAsync(AccountA);

        Assert.Equal(CommunityApiStatus.InvalidResponse, result.Status);
        Assert.False(_refresher.IsRefreshing(AccountA));
    }

    [Fact]
    public async Task 十分钟内刷新过_不请求()
    {
        _data.Stale = false;

        Assert.Null(await _refresher.RefreshIfStaleAsync(AccountA));
        Assert.Equal(0, _data.Calls);
    }

    [Fact]
    public async Task 需要刷新_请求()
    {
        _data.Complete(CommunityResult<GameDataSnapshot>.Ok(Empty));

        Assert.NotNull(await _refresher.RefreshIfStaleAsync(AccountA));
        Assert.Equal(1, _data.Calls);
    }

    [Fact]
    public async Task 登录失效_不请求()
    {
        Assert.Null(await _refresher.RefreshIfStaleAsync(AccountA with { LoginExpired = true }));
        Assert.Equal(0, _data.Calls);
    }

    [Fact]
    public void 主账号_有标记用标记的_没有用第一个()
    {
        CommunityAccount[] noMain = [AccountB, AccountA with { IsMain = false }];

        Assert.Equal(AccountA, MainAccount.Find([AccountB, AccountA]));
        Assert.Equal(AccountB, MainAccount.Find(noMain));
        Assert.Null(MainAccount.Find([]));
    }

    private sealed class FakeDataService : ICommunityDataService
    {
        private int _calls;
        private TaskCompletionSource<CommunityResult<GameDataSnapshot>> _next = New();

        public int Calls => Volatile.Read(ref _calls);

        public bool Stale { get; set; } = true;

        public bool Throw { get; set; }

        public void Complete(CommunityResult<GameDataSnapshot> result) => _next.TrySetResult(result);

        public void Reset() => _next = New();

        public GameDataSnapshot GetCached(CommunityAccount account) => Empty;

        public bool NeedsRefresh(CommunityAccount account, DateTimeOffset now) => Stale;

        public Task<CommunityResult<GameDataSnapshot>> RefreshAsync(CommunityAccount account, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _calls);
            return Throw ? throw new InvalidOperationException("boom") : _next.Task;
        }

        private static TaskCompletionSource<CommunityResult<GameDataSnapshot>> New() =>
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
