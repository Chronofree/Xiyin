using Microsoft.Data.Sqlite;
using Xiyin.Core.Community;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class CommunityDataServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1795156615);

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly PlainCredentialProtector _protector = new();
    private readonly SqliteCommunityAccountStore _accounts;
    private readonly SqliteSnapshotStore _snapshots;
    private readonly FakeCommunityApi _api = new();
    private readonly ManualTimeProvider _time = new(Now);
    private readonly AccessTokenCache _tokenCache;
    private readonly CommunityDataService _service;
    private readonly List<TimeSpan> _delays = [];

    public CommunityDataServiceTests()
    {
        Directory.CreateDirectory(_root);
        var database = new XiyinDatabase(Path.Combine(_root, "data.db"));
        _accounts = new SqliteCommunityAccountStore(database, _protector);
        _snapshots = new SqliteSnapshotStore(database);
        _tokenCache = new AccessTokenCache(_time);
        _service = new CommunityDataService(
            _accounts, _api, new AccessTokenProvider(_api, _tokenCache), _tokenCache, _snapshots, _time, (span, _) =>
            {
                _delays.Add(span);
                return Task.CompletedTask;
            });

        _accounts.SaveLogin([new CommunityRole("u1", "r1", "漂泊者")], new CommunityCredential("t", "d"), Now);
        _api.Daily = _ => CommunityResult<string>.Ok(GameDataSamples.Daily);
        _api.Base = _ => CommunityResult<string>.Ok(GameDataSamples.Base);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private CommunityAccount Account => _accounts.GetAll()[0];

    [Fact]
    public async Task 刷新成功_按顺序请求_等3秒再读_保存两份()
    {
        var result = await _service.RefreshAsync(Account);

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { "token:r1", "refresh:r1", "daily:r1", "base:r1" }, _api.Calls);
        Assert.Equal(new[] { CommunityDataService.ReadDelay }, _delays);
        Assert.Equal(135, result.Value!.Daily!.Energy!.Current);
        Assert.Equal(839, result.Value.Base!.TreasureBoxes[0].Count);
        Assert.Equal(Now, result.Value.DailyAt);
        Assert.Equal(Now, result.Value.BaseAt);
    }

    [Fact]
    public async Task 读缓存_和刷新后一致_没有时都为null()
    {
        Assert.Equal(new GameDataSnapshot(null, null, null, null), _service.GetCached(Account));

        await _service.RefreshAsync(Account);

        var cached = _service.GetCached(Account);
        Assert.Equal(70, cached.Daily!.BattlePassLevel);
        Assert.Equal(80, cached.Base!.Level);
    }

    [Fact]
    public async Task 基本数据失败_每日仍保存_基本保留上次的()
    {
        await _service.RefreshAsync(Account);
        _time.Now = Now.AddMinutes(20);
        _api.Base = _ => CommunityResult<string>.Fail(CommunityApiStatus.Timeout);

        var result = await _service.RefreshAsync(Account);

        Assert.True(result.IsSuccess);
        Assert.Equal(Now.AddMinutes(20), result.Value!.DailyAt);
        Assert.Equal(Now, result.Value.BaseAt);
    }

    [Fact]
    public async Task 每日数据失败_返回失败_不保存()
    {
        _api.Daily = _ => CommunityResult<string>.Fail(CommunityApiStatus.NetworkError);

        var result = await _service.RefreshAsync(Account);

        Assert.Equal(CommunityApiStatus.NetworkError, result.Status);
        Assert.Null(_service.GetCached(Account).Daily);
        Assert.DoesNotContain("base:r1", _api.Calls);
    }

    [Fact]
    public async Task 每日数据解析不了_InvalidResponse()
    {
        _api.Daily = _ => CommunityResult<string>.Ok("{\"no\":1}");

        Assert.Equal(CommunityApiStatus.InvalidResponse, (await _service.RefreshAsync(Account)).Status);
    }

    [Fact]
    public async Task 刷新失败_不读数据()
    {
        _api.Refresh = _ => CommunityResult<bool>.Fail(CommunityApiStatus.ServerError, 500, "系统繁忙");

        var result = await _service.RefreshAsync(Account);

        Assert.Equal("系统繁忙", result.Message);
        Assert.Equal(new[] { "token:r1", "refresh:r1" }, _api.Calls);
        Assert.Empty(_delays);
    }

    [Fact]
    public async Task 访问令牌过期_换新的重试一次_成功()
    {
        var refreshes = 0;
        _api.Refresh = _ => ++refreshes == 1
            ? CommunityResult<bool>.Fail(CommunityApiStatus.LoginExpired, 220)
            : CommunityResult<bool>.Ok(true);

        var result = await _service.RefreshAsync(Account);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, _api.Calls.Count(c => c == "token:r1"));
        Assert.False(Account.LoginExpired);
    }

    [Fact]
    public async Task 重试后仍失效_标记账号失效()
    {
        _api.Refresh = _ => CommunityResult<bool>.Fail(CommunityApiStatus.LoginExpired, 220);

        var result = await _service.RefreshAsync(Account);

        Assert.Equal(CommunityApiStatus.LoginExpired, result.Status);
        Assert.Equal(2, _api.Calls.Count(c => c == "refresh:r1"));
        Assert.True(Account.LoginExpired);
    }

    [Fact]
    public async Task 换不到访问令牌且登录失效_标记账号失效()
    {
        _api.AccessToken = _ => CommunityResult<AccessToken>.Fail(CommunityApiStatus.LoginExpired, 220);

        var result = await _service.RefreshAsync(Account);

        Assert.Equal(CommunityApiStatus.LoginExpired, result.Status);
        Assert.True(Account.LoginExpired);
    }

    [Fact]
    public async Task 登录信息解不开_失效_不发请求()
    {
        _protector.Broken = true;

        var result = await _service.RefreshAsync(Account);

        Assert.Equal(CommunityApiStatus.LoginExpired, result.Status);
        Assert.Empty(_api.Calls);
        Assert.True(Account.LoginExpired);
    }

    [Fact]
    public async Task 超过10分钟才需要刷新()
    {
        Assert.True(_service.NeedsRefresh(Account, Now));

        await _service.RefreshAsync(Account);

        Assert.False(_service.NeedsRefresh(Account, Now.AddMinutes(9)));
        Assert.True(_service.NeedsRefresh(Account, Now.AddMinutes(10)));
    }
}
