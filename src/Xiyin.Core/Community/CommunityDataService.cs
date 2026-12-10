namespace Xiyin.Core.Community;

public sealed record GameDataSnapshot(DailyData? Daily, DateTimeOffset? DailyAt, BaseData? Base, DateTimeOffset? BaseAt);

public interface ICommunityDataService
{
    GameDataSnapshot GetCached(CommunityAccount account);

    bool NeedsRefresh(CommunityAccount account, DateTimeOffset now);

    Task<CommunityResult<GameDataSnapshot>> RefreshAsync(CommunityAccount account, CancellationToken cancellationToken = default);
}

public sealed class CommunityDataService : ICommunityDataService
{
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ReadDelay = TimeSpan.FromSeconds(3);

    private readonly ICommunityAccountStore _accounts;
    private readonly ICommunityApi _api;
    private readonly AccessTokenProvider _tokens;
    private readonly AccessTokenCache _tokenCache;
    private readonly ISnapshotStore _snapshots;
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public CommunityDataService(
        ICommunityAccountStore accounts,
        ICommunityApi api,
        AccessTokenProvider tokens,
        AccessTokenCache tokenCache,
        ISnapshotStore snapshots,
        TimeProvider time,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _accounts = accounts;
        _api = api;
        _tokens = tokens;
        _tokenCache = tokenCache;
        _snapshots = snapshots;
        _time = time;
        _delay = delay ?? ((span, token) => Task.Delay(span, time, token));
    }

    public GameDataSnapshot GetCached(CommunityAccount account)
    {
        var daily = _snapshots.Get(account.UserId, account.RoleId, SnapshotKinds.Daily);
        var basic = _snapshots.Get(account.UserId, account.RoleId, SnapshotKinds.Base);
        var dailyData = daily is null ? null : GameDataParser.ReadDaily(daily.Json);
        var baseData = basic is null ? null : GameDataParser.ReadBase(basic.Json);
        return new GameDataSnapshot(dailyData, dailyData is null ? null : daily!.FetchedAt, baseData, baseData is null ? null : basic!.FetchedAt);
    }

    public bool NeedsRefresh(CommunityAccount account, DateTimeOffset now) =>
        _snapshots.Get(account.UserId, account.RoleId, SnapshotKinds.Daily) is not { } daily
        || now - daily.FetchedAt >= RefreshInterval;

    public async Task<CommunityResult<GameDataSnapshot>> RefreshAsync(CommunityAccount account, CancellationToken cancellationToken = default)
    {
        if (_accounts.GetCredential(account.UserId) is not { } credential)
        {
            Expire(account.UserId);
            return CommunityResult<GameDataSnapshot>.Fail(CommunityApiStatus.LoginExpired);
        }

        var role = new CommunityRole(account.UserId, account.RoleId, account.RoleName);

        var refreshed = await _tokens.WithTokenAsync(credential, role, token => _api.RefreshGameDataAsync(credential, role, token, cancellationToken), cancellationToken);
        if (!refreshed.IsSuccess)
        {
            return Fail(account, refreshed);
        }

        await _delay(ReadDelay, cancellationToken);

        var daily = await _tokens.WithTokenAsync(credential, role, token => _api.GetDailyDataAsync(credential, role, token, cancellationToken), cancellationToken);
        if (!daily.IsSuccess || daily.Value is not { } dailyJson || GameDataParser.ReadDaily(dailyJson) is null)
        {
            return daily.IsSuccess
                ? CommunityResult<GameDataSnapshot>.Fail(CommunityApiStatus.InvalidResponse)
                : Fail(account, daily);
        }

        _snapshots.Save(role, SnapshotKinds.Daily, dailyJson, _time.GetUtcNow());

        var basic = await _tokens.WithTokenAsync(credential, role, token => _api.GetBaseDataAsync(credential, role, token, cancellationToken), cancellationToken);
        if (basic.IsSuccess && basic.Value is { } baseJson && GameDataParser.ReadBase(baseJson) is not null)
        {
            _snapshots.Save(role, SnapshotKinds.Base, baseJson, _time.GetUtcNow());
        }
        else if (basic.Status == CommunityApiStatus.LoginExpired)
        {
            Expire(account.UserId);
        }

        return CommunityResult<GameDataSnapshot>.Ok(GetCached(account));
    }

    private CommunityResult<GameDataSnapshot> Fail<T>(CommunityAccount account, CommunityResult<T> result)
    {
        if (result.Status == CommunityApiStatus.LoginExpired)
        {
            Expire(account.UserId);
        }

        return CommunityResult<GameDataSnapshot>.Fail(result.Status, result.Code, result.Message);
    }

    private void Expire(string userId)
    {
        _accounts.MarkLoginExpired(userId);
        _tokenCache.Invalidate(userId);
    }
}
