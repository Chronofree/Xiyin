using System.Globalization;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Community;

public interface IBriefingService
{
    // 从新到旧
    IReadOnlyList<BriefingRecord> GetRecords(CommunityAccount account, BriefingKind kind);

    // 距上次读取超过 10 分钟
    bool NeedsRefresh(CommunityAccount account, DateTimeOffset now);

    // 读期数列表，再读需要的期数并保存；同一角色同时只读一次
    Task<CommunityResult<bool>> RefreshAsync(CommunityAccount account, CancellationToken cancellationToken = default);

    // 后台每天一次：为每个没失效的角色读一次；今天已读完时返回 false
    Task<bool> RunDailyAsync(CancellationToken cancellationToken = default);
}

public sealed class BriefingService : IBriefingService
{
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(3);

    private const string DayFormat = "yyyy-MM-dd";

    private readonly ICommunityAccountStore _accounts;
    private readonly ICommunityApi _api;
    private readonly AccessTokenProvider _tokens;
    private readonly AccessTokenCache _tokenCache;
    private readonly IBriefingRecordStore _records;
    private readonly ISettingStore _settings;
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Dictionary<string, Task<CommunityResult<bool>>> _running = [];
    private readonly object _lock = new();

    public BriefingService(
        ICommunityAccountStore accounts,
        ICommunityApi api,
        AccessTokenProvider tokens,
        AccessTokenCache tokenCache,
        IBriefingRecordStore records,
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

    public IReadOnlyList<BriefingRecord> GetRecords(CommunityAccount account, BriefingKind kind) =>
        _records.GetAll(account.UserId, account.RoleId, kind);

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
            _settings.Set(SettingKeys.CommunityBriefingLastDone, today.ToString(DayFormat, CultureInfo.InvariantCulture));
        }

        return true;
    }

    // 最新一期每次都读；上一期读到最终结果为止；更早的只在本机没有时读一次
    public static bool ShouldFetch(int position, BriefingRecord? saved) =>
        position == 0 || saved is not { Final: true };

    // 第一次看到某期不是最新一期时记下时间；更早的期数早已结束
    public static DateTimeOffset? ClosedAt(int position, BriefingRecord? saved, DateTimeOffset now) =>
        position == 0 ? null
        : saved?.ClosedAt ?? (position == 1 ? now : DateTimeOffset.UnixEpoch);

    private DateOnly? GetLastDoneDay() =>
        DateOnly.TryParseExact(_settings.Get(SettingKeys.CommunityBriefingLastDone), DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;

    private async Task<CommunityResult<bool>> RunOnceAsync(string key, CommunityAccount account, CancellationToken cancellationToken)
    {
        try
        {
            return await ReadAsync(account, cancellationToken);
        }
        finally
        {
            lock (_lock)
            {
                _running.Remove(key);
            }
        }
    }

    private async Task<CommunityResult<bool>> ReadAsync(CommunityAccount account, CancellationToken cancellationToken)
    {
        if (_accounts.GetCredential(account.UserId) is not { } credential)
        {
            Expire(account.UserId);
            return CommunityResult<bool>.Fail(CommunityApiStatus.LoginExpired);
        }

        var role = new CommunityRole(account.UserId, account.RoleId, account.RoleName);

        var list = await _api.GetBriefingPeriodsAsync(credential, cancellationToken);
        if (!list.IsSuccess || list.Value is not { } listJson)
        {
            return Fail(account, list);
        }

        if (BriefingParser.ReadPeriods(listJson) is not { } periods)
        {
            return CommunityResult<bool>.Fail(CommunityApiStatus.InvalidResponse);
        }

        CommunityResult<bool>? firstFailure = null;
        foreach (var kind in BriefingKinds.All)
        {
            var listed = periods[kind];
            for (var position = 0; position < listed.Count; position++)
            {
                var period = listed[position];
                var saved = _records.Get(account.UserId, account.RoleId, kind, period.Index);
                if (!ShouldFetch(position, saved))
                {
                    continue;
                }

                var read = await _tokens.WithTokenAsync(
                    credential, role, token => _api.GetBriefingAsync(credential, role, token, kind, period.Index, cancellationToken), cancellationToken);
                if (read.Status == CommunityApiStatus.LoginExpired)
                {
                    return Fail(account, read);
                }

                if (!read.IsSuccess || read.Value is not { } json || BriefingParser.Read(json) is null)
                {
                    firstFailure ??= read.IsSuccess
                        ? CommunityResult<bool>.Fail(CommunityApiStatus.InvalidResponse)
                        : CommunityResult<bool>.Fail(read.Status, read.Code, read.Message);
                    continue;
                }

                var now = _time.GetUtcNow();
                _records.Save(role, new BriefingRecord(kind, period.Index, period.Title, now, ClosedAt(position, saved, now), json));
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
