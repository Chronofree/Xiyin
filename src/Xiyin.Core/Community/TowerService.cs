using System.Globalization;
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
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ReadDelay = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(3);

    private const string DayFormat = "yyyy-MM-dd";

    private readonly ICommunityAccountStore _accounts;
    private readonly ICommunityApi _api;
    private readonly AccessTokenProvider _tokens;
    private readonly AccessTokenCache _tokenCache;
    private readonly ITowerRecordStore _records;
    private readonly ISettingStore _settings;
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Dictionary<string, Task<CommunityResult<bool>>> _running = [];
    private readonly object _lock = new();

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
        _accounts = accounts;
        _api = api;
        _tokens = tokens;
        _tokenCache = tokenCache;
        _records = records;
        _settings = settings;
        _time = time;
        _delay = delay ?? ((span, token) => Task.Delay(span, time, token));
    }

    public IReadOnlyList<TowerPeriod> GetPeriods(CommunityAccount account, TowerKind kind) =>
        _records.GetPeriods(account.UserId, account.RoleId, kind);

    public TowerRecord? Get(CommunityAccount account, TowerKind kind, DateTimeOffset endAt) =>
        _records.Get(account.UserId, account.RoleId, kind, endAt);

    public bool NeedsRefresh(CommunityAccount account, DateTimeOffset now) =>
        _records.GetLastFetched(account.UserId, account.RoleId) is not { } last || now - last >= RefreshInterval;

    public Task<CommunityResult<bool>> RefreshAsync(CommunityAccount account, CancellationToken cancellationToken = default)
    {
        var key = account.UserId + "/" + account.RoleId;
        lock (_lock)
        {
            if (_running.TryGetValue(key, out var running))
            {
                return running;
            }

            var task = RunOnceAsync(key, account, cancellationToken);
            if (!task.IsCompleted)
            {
                _running[key] = task;
            }

            return task;
        }
    }

    public async Task<bool> RunDailyAsync(CancellationToken cancellationToken = default)
    {
        var today = SignSchedule.ServerDay(_time.GetUtcNow());
        if (GetLastDoneDay() is { } done && done >= today)
        {
            return false;
        }

        var allDone = true;
        var expiredUsers = new HashSet<string>();
        foreach (var account in _accounts.GetAll().Where(a => !a.LoginExpired))
        {
            if (expiredUsers.Contains(account.UserId))
            {
                continue;
            }

            await _delay(Gap, cancellationToken);
            var result = await RefreshAsync(account, cancellationToken);
            if (result.Status == CommunityApiStatus.LoginExpired)
            {
                expiredUsers.Add(account.UserId);
            }
            else if (!result.IsSuccess)
            {
                allDone = false;
            }
        }

        if (allDone)
        {
            _settings.Set(SettingKeys.CommunityTowerLastDone, today.ToString(DayFormat, CultureInfo.InvariantCulture));
        }

        return true;
    }

    private DateOnly? GetLastDoneDay() =>
        DateOnly.TryParseExact(_settings.Get(SettingKeys.CommunityTowerLastDone), DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;

    private async Task<CommunityResult<bool>> RunOnceAsync(string key, CommunityAccount account, CancellationToken cancellationToken)
    {
        try
        {
            return await ReadAllAsync(account, cancellationToken);
        }
        finally
        {
            lock (_lock)
            {
                _running.Remove(key);
            }
        }
    }

    private async Task<CommunityResult<bool>> ReadAllAsync(CommunityAccount account, CancellationToken cancellationToken)
    {
        if (_accounts.GetCredential(account.UserId) is not { } credential)
        {
            Expire(account.UserId);
            return CommunityResult<bool>.Fail(CommunityApiStatus.LoginExpired);
        }

        var role = new CommunityRole(account.UserId, account.RoleId, account.RoleName);

        // 不先刷新会读到旧快照
        var refreshed = await _tokens.WithTokenAsync(credential, role, token => _api.RefreshGameDataAsync(credential, role, token, cancellationToken), cancellationToken);
        if (!refreshed.IsSuccess)
        {
            return Fail(account, refreshed);
        }

        await _delay(ReadDelay, cancellationToken);

        CommunityResult<bool>? firstFailure = null;
        foreach (var kind in TowerKinds.All)
        {
            var read = await _tokens.WithTokenAsync(credential, role, token => _api.GetTowerDataAsync(credential, role, token, kind, cancellationToken), cancellationToken);
            if (read.Status == CommunityApiStatus.LoginExpired)
            {
                return Fail(account, read);
            }

            if (!read.IsSuccess || read.Value is not { } json)
            {
                firstFailure ??= CommunityResult<bool>.Fail(read.Status, read.Code, read.Message);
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

    private CommunityResult<bool> Fail<T>(CommunityAccount account, CommunityResult<T> result)
    {
        if (result.Status == CommunityApiStatus.LoginExpired)
        {
            Expire(account.UserId);
        }

        return CommunityResult<bool>.Fail(result.Status, result.Code, result.Message);
    }

    private void Expire(string userId)
    {
        _accounts.MarkLoginExpired(userId);
        _tokenCache.Invalidate(userId);
    }
}
