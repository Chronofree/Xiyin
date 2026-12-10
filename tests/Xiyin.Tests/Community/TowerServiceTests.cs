using Microsoft.Data.Sqlite;
using Xiyin.Core.Community;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class TowerServiceTests : IDisposable
{
    private static readonly TimeSpan Cn = TimeSpan.FromHours(8);
    private static readonly DateTimeOffset Now = TowerSamples.FetchedAt;
    private static readonly DateTimeOffset AdversityEnd = new(2026, 12, 7, 4, 0, 0, Cn);
    private static readonly DateTimeOffset MatrixEnd = new(2026, 11, 12, 4, 0, 0, Cn);
    private static readonly DateTimeOffset SlashEnd = new(2026, 11, 23, 4, 0, 0, Cn);

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly PlainCredentialProtector _protector = new();
    private readonly SqliteCommunityAccountStore _accounts;
    private readonly SqliteTowerRecordStore _records;
    private readonly InMemorySettingStore _settings = new();
    private readonly FakeCommunityApi _api = new();
    private readonly ManualTimeProvider _time = new(Now);
    private readonly AccessTokenCache _tokenCache;
    private readonly TowerService _service;
    private readonly List<TimeSpan> _delays = [];

    public TowerServiceTests()
    {
        Directory.CreateDirectory(_root);
        var database = new XiyinDatabase(Path.Combine(_root, "data.db"));
        _accounts = new SqliteCommunityAccountStore(database, _protector);
        _records = new SqliteTowerRecordStore(database);
        _tokenCache = new AccessTokenCache(_time);
        _service = new TowerService(
            _accounts, _api, new AccessTokenProvider(_api, _tokenCache), _tokenCache, _records, _settings, _time, (span, _) =>
            {
                _delays.Add(span);
                return Task.CompletedTask;
            });

        _accounts.SaveLogin([new CommunityRole("u1", "r1", "甲")], new CommunityCredential("t", "d"), Now);
        _api.Tower = (_, kind) => CommunityResult<string>.Ok(TowerSamples.For(kind));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private CommunityAccount Account => _accounts.GetAll()[0];

    [Fact]
    public async Task 先刷新_等3秒_再读三种_按期保存()
    {
        var result = await _service.RefreshAsync(Account);

        Assert.True(result.IsSuccess);
        Assert.Equal(
            new[] { "token:r1", "refresh:r1", "tower:adversity:r1", "tower:matrix:r1", "tower:slash:r1" },
            _api.Calls);
        Assert.Equal(new[] { TowerService.ReadDelay }, _delays);
        Assert.Equal(AdversityEnd, Assert.Single(_service.GetPeriods(Account, TowerKind.Adversity)).EndAt);
        Assert.Equal(MatrixEnd, Assert.Single(_service.GetPeriods(Account, TowerKind.Matrix)).EndAt);
        Assert.Equal(SlashEnd, Assert.Single(_service.GetPeriods(Account, TowerKind.Slash)).EndAt);
        Assert.Equal(TowerSamples.Slash, _service.Get(Account, TowerKind.Slash, SlashEnd)!.Json);
    }

    [Fact]
    public async Task 第二天再读_同一期覆盖_新一期另存()
    {
        await _service.RefreshAsync(Account);
        _time.Now = Now.AddDays(1);

        await _service.RefreshAsync(Account);

        // 剩余时间不变 → 结束时间往后一天，算新的一期
        Assert.Equal(2, _service.GetPeriods(Account, TowerKind.Slash).Count);
        Assert.Equal(SlashEnd.AddDays(1), _service.GetPeriods(Account, TowerKind.Slash)[0].EndAt);
    }

    [Fact]
    public async Task 刷新失败_不读不存()
    {
        _api.Refresh = _ => CommunityResult<bool>.Fail(CommunityApiStatus.Timeout);

        var result = await _service.RefreshAsync(Account);

        Assert.Equal(CommunityApiStatus.Timeout, result.Status);
        Assert.DoesNotContain(_api.Calls, c => c.StartsWith("tower:", StringComparison.Ordinal));
        Assert.Empty(_service.GetPeriods(Account, TowerKind.Adversity));
    }

    [Fact]
    public async Task 一种失败_其他照常保存_返回第一个失败()
    {
        _api.Tower = (_, kind) => kind == TowerKind.Matrix
            ? CommunityResult<string>.Fail(CommunityApiStatus.ServerError, 500, "系统繁忙")
            : CommunityResult<string>.Ok(TowerSamples.For(kind));

        var result = await _service.RefreshAsync(Account);

        Assert.Equal("系统繁忙", result.Message);
        Assert.Single(_service.GetPeriods(Account, TowerKind.Adversity));
        Assert.Empty(_service.GetPeriods(Account, TowerKind.Matrix));
        Assert.Single(_service.GetPeriods(Account, TowerKind.Slash));
    }

    [Fact]
    public async Task 返回内容解析不了_InvalidResponse()
    {
        _api.Tower = (_, kind) => CommunityResult<string>.Ok(kind == TowerKind.Slash ? "[1]" : TowerSamples.For(kind));

        var result = await _service.RefreshAsync(Account);

        Assert.Equal(CommunityApiStatus.InvalidResponse, result.Status);
        Assert.Empty(_service.GetPeriods(Account, TowerKind.Slash));
    }

    [Fact]
    public async Task 没解锁_不保存_算成功()
    {
        _api.Tower = (_, kind) => CommunityResult<string>.Ok(kind == TowerKind.Matrix ? TowerSamples.Locked : TowerSamples.For(kind));

        var result = await _service.RefreshAsync(Account);

        Assert.True(result.IsSuccess);
        Assert.Empty(_service.GetPeriods(Account, TowerKind.Matrix));
    }

    [Fact]
    public async Task 读的时候登录失效_标记账号失效_不再读后面的()
    {
        _api.Tower = (_, _) => CommunityResult<string>.Fail(CommunityApiStatus.LoginExpired, 220);

        var result = await _service.RefreshAsync(Account);

        Assert.Equal(CommunityApiStatus.LoginExpired, result.Status);
        Assert.True(Account.LoginExpired);
        Assert.Equal(2, _api.Calls.Count(c => c.StartsWith("tower:", StringComparison.Ordinal)));
        Assert.DoesNotContain("tower:matrix:r1", _api.Calls);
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
    public async Task 同一角色同时只读一次()
    {
        var gate = new TaskCompletionSource();
        var service = new TowerService(
            _accounts, _api, new AccessTokenProvider(_api, _tokenCache), _tokenCache, _records, _settings, _time, (_, _) => gate.Task);

        var first = service.RefreshAsync(Account);
        var second = service.RefreshAsync(Account);
        Assert.Same(first, second);

        gate.SetResult();
        await first;
        Assert.Single(_api.Calls, c => c == "refresh:r1");

        await service.RefreshAsync(Account);
        Assert.Equal(2, _api.Calls.Count(c => c == "refresh:r1"));
    }

    [Fact]
    public async Task 超过10分钟才需要再读()
    {
        Assert.True(_service.NeedsRefresh(Account, Now));

        await _service.RefreshAsync(Account);

        Assert.False(_service.NeedsRefresh(Account, Now.AddMinutes(9)));
        Assert.True(_service.NeedsRefresh(Account, Now.AddMinutes(10)));
    }

    [Fact]
    public async Task 每天一次_每个角色前等3秒_读完记今天完成()
    {
        _accounts.SaveLogin([new CommunityRole("u2", "r2", "乙")], new CommunityCredential("t2", "d2"), Now);

        Assert.True(await _service.RunDailyAsync());

        Assert.Contains("refresh:r1", _api.Calls);
        Assert.Contains("refresh:r2", _api.Calls);
        Assert.Equal(new[] { TowerService.Gap, TowerService.ReadDelay, TowerService.Gap, TowerService.ReadDelay }, _delays);
        Assert.Equal("2026-11-20", _settings.Get(SettingKeys.CommunityTowerLastDone));

        _api.Calls.Clear();
        Assert.False(await _service.RunDailyAsync());
        Assert.Empty(_api.Calls);
    }

    [Fact]
    public async Task 每天一次_有失败不记完成_下次再读()
    {
        _api.Refresh = _ => CommunityResult<bool>.Fail(CommunityApiStatus.NetworkError);

        await _service.RunDailyAsync();

        Assert.Null(_settings.Get(SettingKeys.CommunityTowerLastDone));
        _api.Refresh = _ => CommunityResult<bool>.Ok(true);
        Assert.True(await _service.RunDailyAsync());
        Assert.Equal("2026-11-20", _settings.Get(SettingKeys.CommunityTowerLastDone));
    }

    [Fact]
    public async Task 每天一次_跳过已失效的账号_失效不算失败()
    {
        _accounts.SaveLogin([new CommunityRole("u2", "r2", "乙")], new CommunityCredential("t2", "d2"), Now);
        _accounts.MarkLoginExpired("u2");
        _api.Refresh = role => role.RoleId == "r1"
            ? CommunityResult<bool>.Fail(CommunityApiStatus.LoginExpired, 220)
            : CommunityResult<bool>.Ok(true);

        await _service.RunDailyAsync();

        Assert.DoesNotContain("refresh:r2", _api.Calls);
        Assert.Equal("2026-11-20", _settings.Get(SettingKeys.CommunityTowerLastDone));
    }
}
