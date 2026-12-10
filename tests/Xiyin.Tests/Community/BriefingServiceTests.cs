using Microsoft.Data.Sqlite;
using Xiyin.Core.Community;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class BriefingServiceTests : IDisposable
{
    private static readonly TimeSpan Cn = TimeSpan.FromHours(8);
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 0, 15, 0, Cn);

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly PlainCredentialProtector _protector = new();
    private readonly SqliteCommunityAccountStore _accounts;
    private readonly SqliteBriefingRecordStore _records;
    private readonly InMemorySettingStore _settings = new();
    private readonly FakeCommunityApi _api = new();
    private readonly ManualTimeProvider _time = new(Now);
    private readonly AccessTokenCache _tokenCache;
    private readonly BriefingService _service;
    private readonly List<TimeSpan> _delays = [];

    public BriefingServiceTests()
    {
        Directory.CreateDirectory(_root);
        var database = new XiyinDatabase(Path.Combine(_root, "data.db"));
        _accounts = new SqliteCommunityAccountStore(database, _protector);
        _records = new SqliteBriefingRecordStore(database);
        _tokenCache = new AccessTokenCache(_time);
        _service = new BriefingService(
            _accounts, _api, new AccessTokenProvider(_api, _tokenCache), _tokenCache, _records, _settings, _time, (span, _) =>
            {
                _delays.Add(span);
                return Task.CompletedTask;
            });

        _accounts.SaveLogin([new CommunityRole("u1", "r1", "甲")], new CommunityCredential("t", "d"), Now);
        _api.BriefingPeriods = () => CommunityResult<string>.Ok(BriefingSamples.Periods);
        _api.Briefing = (_, _, _) => CommunityResult<string>.Ok(BriefingSamples.Month);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private CommunityAccount Account => _accounts.GetAll()[0];

    private IEnumerable<string> BriefingCalls => _api.Calls.Where(c => c.StartsWith("briefing:", StringComparison.Ordinal));

    [Fact]
    public async Task 第一次_列表里的期数都读一遍并保存()
    {
        var result = await _service.RefreshAsync(Account);

        Assert.True(result.IsSuccess);
        Assert.Equal("periods", _api.Calls[0]);
        Assert.Equal(9, BriefingCalls.Count());
        Assert.Equal(new[] { 202647, 202646, 202645, 202644 }, _service.GetRecords(Account, BriefingKind.Week).Select(r => r.Index));
        Assert.Equal("3.8版本", _service.GetRecords(Account, BriefingKind.Version)[0].Title);
    }

    [Fact]
    public async Task 结束时间_最新一期为空_上一期记现在_更早的记很久以前()
    {
        await _service.RefreshAsync(Account);

        var weeks = _service.GetRecords(Account, BriefingKind.Week);
        Assert.Null(weeks[0].ClosedAt);
        Assert.Equal(Now, weeks[1].ClosedAt);
        Assert.False(weeks[1].Final);
        Assert.True(weeks[2].Final);
        Assert.True(weeks[3].Final);
    }

    [Fact]
    public async Task 第二天_只读最新一期和还没定下来的上一期()
    {
        await _service.RefreshAsync(Account);
        _api.Calls.Clear();
        _time.Now = Now.AddDays(1);

        await _service.RefreshAsync(Account);

        Assert.Equal(
            new[]
            {
                "briefing:week:202647:r1", "briefing:week:202646:r1",
                "briefing:month:202611:r1", "briefing:month:202610:r1",
                "briefing:version:30800:r1", "briefing:version:30700:r1",
            },
            BriefingCalls);
        Assert.True(_service.GetRecords(Account, BriefingKind.Week)[1].Final);

        // 第三天只剩最新一期
        _api.Calls.Clear();
        _time.Now = Now.AddDays(2);
        await _service.RefreshAsync(Account);
        Assert.Equal(new[] { "briefing:week:202647:r1", "briefing:month:202611:r1", "briefing:version:30800:r1" }, BriefingCalls);
    }

    [Fact]
    public async Task 换新一期_原来的最新一期变成上一期_从这时开始算()
    {
        await _service.RefreshAsync(Account);
        _time.Now = Now.AddDays(3);
        _api.BriefingPeriods = () => CommunityResult<string>.Ok(
            BriefingSamples.Periods.Replace("""{"title":"10月26日~11月1日","index":202644},""", """{"title":"11月23日~11月29日","index":202648},"""));

        await _service.RefreshAsync(Account);

        var previous = _records.Get("u1", "r1", BriefingKind.Week, 202647)!;
        Assert.Equal(Now.AddDays(3), previous.ClosedAt);
        Assert.Null(_records.Get("u1", "r1", BriefingKind.Week, 202648)!.ClosedAt);
    }

    [Fact]
    public async Task 列表失败_不读明细()
    {
        _api.BriefingPeriods = () => CommunityResult<string>.Fail(CommunityApiStatus.Timeout);

        var result = await _service.RefreshAsync(Account);

        Assert.Equal(CommunityApiStatus.Timeout, result.Status);
        Assert.Empty(BriefingCalls);
    }

    [Fact]
    public async Task 一期失败_其他照常保存_返回第一个失败()
    {
        _api.Briefing = (_, _, period) => period == 202610
            ? CommunityResult<string>.Fail(CommunityApiStatus.ServerError, 500, "系统繁忙")
            : CommunityResult<string>.Ok(BriefingSamples.Month);

        var result = await _service.RefreshAsync(Account);

        Assert.Equal("系统繁忙", result.Message);
        Assert.Null(_records.Get("u1", "r1", BriefingKind.Month, 202610));
        Assert.Equal(8, _records.GetAll("u1", "r1", BriefingKind.Week).Count + _records.GetAll("u1", "r1", BriefingKind.Month).Count
            + _records.GetAll("u1", "r1", BriefingKind.Version).Count);
    }

    [Fact]
    public async Task 明细没有内容_InvalidResponse_不保存()
    {
        _api.Briefing = (_, _, period) => CommunityResult<string>.Ok(period == 30800 ? "{}" : BriefingSamples.Month);

        var result = await _service.RefreshAsync(Account);

        Assert.Equal(CommunityApiStatus.InvalidResponse, result.Status);
        Assert.Null(_records.Get("u1", "r1", BriefingKind.Version, 30800));
    }

    [Fact]
    public async Task 登录失效_标记账号_不再读()
    {
        _api.BriefingPeriods = () => CommunityResult<string>.Fail(CommunityApiStatus.LoginExpired, 220);

        var result = await _service.RefreshAsync(Account);

        Assert.Equal(CommunityApiStatus.LoginExpired, result.Status);
        Assert.True(Account.LoginExpired);
        Assert.Empty(BriefingCalls);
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
    public async Task 每天一次_读完记今天完成_有失败下次再读()
    {
        _api.BriefingPeriods = () => CommunityResult<string>.Fail(CommunityApiStatus.NetworkError);

        Assert.True(await _service.RunDailyAsync());
        Assert.Null(_settings.Get(SettingKeys.CommunityBriefingLastDone));
        Assert.Equal(new[] { BriefingService.Gap }, _delays);

        _api.BriefingPeriods = () => CommunityResult<string>.Ok(BriefingSamples.Periods);
        Assert.True(await _service.RunDailyAsync());
        Assert.Equal("2026-11-21", _settings.Get(SettingKeys.CommunityBriefingLastDone));
        Assert.False(await _service.RunDailyAsync());
    }

    [Fact]
    public void 读取规则()
    {
        var final = new BriefingRecord(BriefingKind.Week, 1, "", Now, DateTimeOffset.UnixEpoch, "{}");
        var open = final with { ClosedAt = Now };

        Assert.True(BriefingService.ShouldFetch(0, final));
        Assert.False(BriefingService.ShouldFetch(1, final));
        Assert.True(BriefingService.ShouldFetch(1, open));
        Assert.True(BriefingService.ShouldFetch(3, null));
        Assert.Null(BriefingService.ClosedAt(0, open, Now));
        Assert.Equal(Now, BriefingService.ClosedAt(1, null, Now));
        Assert.Equal(DateTimeOffset.UnixEpoch, BriefingService.ClosedAt(2, null, Now));
        Assert.Equal(Now, BriefingService.ClosedAt(3, open, Now.AddDays(5)));
    }
}
