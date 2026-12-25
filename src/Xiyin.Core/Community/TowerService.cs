using Xiyin.Core.Storage;

namespace Xiyin.Core.Community;

public interface ITowerService
{
    IReadOnlyList<TowerPeriod> GetPeriods(CommunityAccount account, TowerKind kind);

    TowerRecord? Get(CommunityAccount account, TowerKind kind, DateTimeOffset endAt);

    // 距上次读取超过 10 分钟
    bool NeedsRefresh(CommunityAccount account, DateTimeOffset now);

    // 请服务器刷新 → 等 3 秒 → 读三种并按期保存；同一角色同时只读一次
    Task<CommunityResult<bool>> RefreshAsync(CommunityAccount account, CancellationToken cancellationToken = default);

    // 后台每天一次：为每个没失效的角色读一次；今天已读完时返回 false
    Task<bool> RunDailyAsync(CancellationToken cancellationToken = default);
}

public sealed class TowerService : ITowerService
{
    public static readonly TimeSpan ReadDelay = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan Gap = AccountDataReader.Gap;

    private readonly ICommunityApi _api;
    private readonly AccessTokenProvider _tokens;
    private readonly ITowerRecordStore _records;
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly AccountDataReader _reader;

    public TowerService(
        ICommunityAccountStore accounts,
        ICommunityApi api,
        AccessTokenProvider tokens,
        AccessTokenCache tokenCache,
        ITowerRecordStore records,
        ISettingStore settings,
        TimeProvider time,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _api = api;
        _tokens = tokens;
        _records = records;
        _time = time;
        _delay = delay ?? ((span, token) => Task.Delay(span, time, token));
        _reader = new AccountDataReader(accounts, tokenCache, settings, time, _delay, SettingKeys.CommunityTowerLastDone, ReadAllAsync);
    }

    public IReadOnlyList<TowerPeriod> GetPeriods(CommunityAccount account, TowerKind kind) =>
        _records.GetPeriods(account.UserId, account.RoleId, kind);

    public TowerRecord? Get(CommunityAccount account, TowerKind kind, DateTimeOffset endAt) =>
        _records.Get(account.UserId, account.RoleId, kind, endAt);

    public bool NeedsRefresh(CommunityAccount account, DateTimeOffset now) =>
        AccountDataReader.NeedsRefresh(_records.GetLastFetched(account.UserId, account.RoleId), now);

    public Task<CommunityResult<bool>> RefreshAsync(CommunityAccount account, CancellationToken cancellationToken = default) =>
        _reader.RefreshAsync(account, cancellationToken);

    public Task<bool> RunDailyAsync(CancellationToken cancellationToken = default) => _reader.RunDailyAsync(cancellationToken);

    private async Task<CommunityResult<bool>> ReadAllAsync(CommunityCredential credential, CommunityRole role, CancellationToken cancellationToken)
    {
        // 不先刷新会读到旧快照
        var refreshed = await _tokens.WithTokenAsync(credential, role, token => _api.RefreshGameDataAsync(credential, role, token, cancellationToken), cancellationToken);
        if (!refreshed.IsSuccess)
        {
            return refreshed.FailAs<bool>();
        }

        await _delay(ReadDelay, cancellationToken);

        CommunityResult<bool>? firstFailure = null;
        foreach (var kind in TowerKinds.All)
        {
            var read = await _tokens.WithTokenAsync(credential, role, token => _api.GetTowerDataAsync(credential, role, token, kind, cancellationToken), cancellationToken);
            if (read.Status == CommunityApiStatus.LoginExpired)
            {
                return read.FailAs<bool>();
            }

            if (!read.IsSuccess || read.Value is not { } json)
            {
                firstFailure ??= read.FailAs<bool>();
                continue;
            }

            if (TowerParser.ReadPeriod(kind, json) is not { } info)
            {
                firstFailure ??= CommunityResult<bool>.Fail(CommunityApiStatus.InvalidResponse);
                continue;
            }

            // 没解锁时没有剩余时间，不保存
            if (info.RemainingMs is { } remaining)
            {
                var now = _time.GetUtcNow();
                _records.Save(role, kind, TowerPeriods.EndOf(now, remaining), now, info.HasRecord, json);
            }
        }

        return firstFailure ?? CommunityResult<bool>.Ok(true);
    }
}
