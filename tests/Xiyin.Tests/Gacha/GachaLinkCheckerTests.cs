using Xiyin.Core.Gacha;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Gacha;

public sealed class GachaLinkCheckerTests
{
    private static readonly GachaLink LogLink = GachaSamples.Link;
    private static readonly GachaLink SavedLink = GachaSamples.Link with { Url = "saved-link", PlayerId = "200000002" };

    private readonly FakeGameLocator _locator = new(@"D:\Games\Wuthering Waves Game");
    private readonly FakeGachaLogReader _log = new();
    private readonly FakeGachaSyncService _sync = new();
    private readonly StubApi _api = new();
    private readonly GachaLinkChecker _checker;

    public GachaLinkCheckerTests() => _checker = new GachaLinkChecker(_locator, _log, _sync, _api);

    [Fact]
    public async Task 日志里有链接且有效_用它_只查一次_不拉取记录()
    {
        _log.Result = new GachaLinkResult(GachaLinkStatus.Found, LogLink);
        _sync.Saved = SavedLink;

        var check = await _checker.FindAsync();

        Assert.Equal(new GachaLinkCheck(LogLink), check);
        Assert.Equal(new[] { LogLink }, _api.Queried);
        Assert.Empty(_sync.Used);
    }

    [Fact]
    public async Task 日志里没有_用保存的链接()
    {
        _sync.Saved = SavedLink;

        Assert.Equal(SavedLink, (await _checker.FindAsync()).Link);
    }

    [Theory]
    [InlineData(GachaLinkStatus.LinkNotFound, GachaUpdateKind.NeedOpenRecord)]
    [InlineData(GachaLinkStatus.LoggingDisabled, GachaUpdateKind.LoggingDisabled)]
    [InlineData(GachaLinkStatus.LogUnreadable, GachaUpdateKind.LogUnreadable)]
    public async Task 一个链接都没有_说明原因_不查询(GachaLinkStatus status, GachaUpdateKind expected)
    {
        _log.Result = new GachaLinkResult(status);

        Assert.Equal(new GachaLinkCheck(null, expected), await _checker.FindAsync());
        Assert.Empty(_api.Queried);
    }

    [Fact]
    public async Task 找不到游戏目录_也没有保存的链接()
    {
        _locator.Directory = null;

        Assert.Equal(new GachaLinkCheck(null, GachaUpdateKind.NoGameDirectory), await _checker.FindAsync());
    }

    [Fact]
    public async Task 日志里的链接失效_不给链接_提示重新打开记录()
    {
        _log.Result = new GachaLinkResult(GachaLinkStatus.Found, LogLink);
        _api.Result = GachaApiResult.Fail(GachaApiStatus.ServerError, -1);

        Assert.Equal(new GachaLinkCheck(null, GachaUpdateKind.NeedOpenRecord, Expired: true), await _checker.FindAsync());
    }

    [Fact]
    public async Task 保存的链接失效_说明日志的问题()
    {
        _log.Result = new GachaLinkResult(GachaLinkStatus.LoggingDisabled);
        _sync.Saved = SavedLink;
        _api.Result = GachaApiResult.Fail(GachaApiStatus.ServerError, -1);

        Assert.Equal(new GachaLinkCheck(null, GachaUpdateKind.LoggingDisabled, Expired: true), await _checker.FindAsync());
    }

    [Theory]
    [InlineData(GachaApiStatus.NetworkError)]
    [InlineData(GachaApiStatus.Timeout)]
    [InlineData(GachaApiStatus.HttpError)]
    [InlineData(GachaApiStatus.InvalidResponse)]
    public async Task 没能确认是否有效_不给链接(GachaApiStatus status)
    {
        _log.Result = new GachaLinkResult(GachaLinkStatus.Found, LogLink);
        _api.Result = GachaApiResult.Fail(status);

        var check = await _checker.FindAsync();

        Assert.Null(check.Link);
        Assert.False(check.Expired);
        Assert.Equal(status, check.Failure?.Status);
    }

    private sealed class StubApi : IGachaApi
    {
        public GachaApiResult Result { get; set; } = new(GachaApiStatus.Success, []);

        public List<GachaLink> Queried { get; } = [];

        public Task<GachaApiResult> QueryAsync(GachaLink link, int poolType, CancellationToken cancellationToken = default)
        {
            Queried.Add(link);
            return Task.FromResult(Result);
        }
    }
}
