using Xiyin.Core.Gacha;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Gacha;

public sealed class GachaSyncServiceTests
{
    private readonly FakeGachaApi _api = new();
    private readonly InMemoryGachaRecordStore _store = new();
    private readonly InMemorySettingStore _settings = new();
    private readonly GachaSyncService _service;

    public GachaSyncServiceTests()
    {
        _service = new GachaSyncService(_api, _store, _settings, TimeSpan.Zero);
    }

    [Fact]
    public async Task 依次请求1到13全部卡池()
    {
        await _service.SyncAsync(GachaSamples.Link);

        Assert.Equal(Enumerable.Range(1, 13), _api.Requested);
    }

    [Fact]
    public async Task 全部成功_合并保存_记下链接()
    {
        _api.Results[1] = Success(GachaSamples.TenPull("2026-11-12 11:16:30"));
        _api.Results[3] = Success([GachaSamples.Item("2026-11-17 02:04:43")]);

        var result = await _service.SyncAsync(GachaSamples.Link);

        Assert.True(result.Succeeded);
        Assert.Equal("100000001", result.PlayerId);
        Assert.Equal(11, result.Added);
        Assert.Equal(10, result.Fetched[1]);
        Assert.Equal(0, result.Fetched[2]);
        Assert.Equal(1, result.Fetched[3]);
        Assert.Equal(11, _store.Records.Count);
        Assert.Equal(GachaSamples.Link.Url, _settings.Get(SettingKeys.GachaLastLink));
    }

    [Fact]
    public async Task 有一个卡池失败_全部不存_不记链接_停在失败的卡池()
    {
        _api.Results[1] = Success(GachaSamples.TenPull("2026-11-12 11:16:30"));
        _api.Results[5] = GachaApiResult.Fail(GachaApiStatus.ServerError, -1, "链接已失效");

        var result = await _service.SyncAsync(GachaSamples.Link);

        Assert.False(result.Succeeded);
        Assert.Equal(5, result.FailedPoolType);
        Assert.Equal(GachaApiStatus.ServerError, result.Failure?.Status);
        Assert.Equal(Enumerable.Range(1, 5), _api.Requested);
        Assert.Empty(_store.Records);
        Assert.Null(_settings.Get(SettingKeys.GachaLastLink));
    }

    [Fact]
    public async Task 再拉一次相同数据_新增为0()
    {
        _api.Results[1] = Success(GachaSamples.TenPull("2026-11-12 11:16:30"));
        await _service.SyncAsync(GachaSamples.Link);

        var again = await _service.SyncAsync(GachaSamples.Link);

        Assert.True(again.Succeeded);
        Assert.Equal(0, again.Added);
    }

    [Fact]
    public async Task 每完成一个卡池报告一次进度()
    {
        var reported = new List<int>();

        await _service.SyncAsync(GachaSamples.Link, new SyncProgress(reported.Add));

        Assert.Equal(Enumerable.Range(1, 13), reported);
    }

    [Fact]
    public void 没有保存过链接_返回null()
    {
        Assert.Null(_service.GetSavedLink());
    }

    [Fact]
    public async Task 成功后能取回保存的链接()
    {
        await _service.SyncAsync(GachaSamples.Link);

        Assert.Equal(GachaSamples.Link, _service.GetSavedLink());
    }

    private static GachaApiResult Success(IReadOnlyList<GachaApiItem> items) => new(GachaApiStatus.Success, items, 0, "success");

    private sealed class SyncProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }

    private sealed class FakeGachaApi : IGachaApi
    {
        public Dictionary<int, GachaApiResult> Results { get; } = [];

        public List<int> Requested { get; } = [];

        public Task<GachaApiResult> QueryAsync(GachaLink link, int poolType, CancellationToken cancellationToken = default)
        {
            Requested.Add(poolType);
            return Task.FromResult(Results.GetValueOrDefault(poolType) ?? new GachaApiResult(GachaApiStatus.Success, []));
        }
    }

    private sealed class InMemoryGachaRecordStore : IGachaRecordStore
    {
        public Dictionary<(string, string), GachaRecord> Records { get; } = [];

        public int Merge(IReadOnlyCollection<GachaRecord> records) =>
            records.Count(r => Records.TryAdd((r.PlayerId, r.Id), r));

        public IReadOnlyList<GachaRecord> GetAll(string playerId) =>
            Records.Values.Where(r => r.PlayerId == playerId).OrderBy(r => r.Time).ThenBy(r => r.Id).ToList();

        public IReadOnlyList<string> GetPlayerIds() => Records.Keys.Select(k => k.Item1).Distinct().Order().ToList();

        public int DeletePlayer(string playerId) =>
            Records.Keys.Where(k => k.Item1 == playerId).ToList().Count(k => Records.Remove(k));
    }
}