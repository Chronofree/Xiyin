using System.Globalization;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Community;

// 深塔和简报共用的读取流程：同一角色同时只读一次，每天为所有角色读一次，登录失效时标记账号。
// read 只负责读取和保存一个角色的数据
internal sealed class AccountDataReader(
    ICommunityAccountStore accounts,
    AccessTokenCache tokenCache,
    ISettingStore settings,
    TimeProvider time,
    Func<TimeSpan, CancellationToken, Task> delay,
    string lastDoneKey,
    Func<CommunityCredential, CommunityRole, CancellationToken, Task<CommunityResult<bool>>> read)
{
    // 每天读取时，两个角色之间的间隔
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(10);

    private const string DayFormat = "yyyy-MM-dd";

    private readonly Dictionary<string, Task<CommunityResult<bool>>> _running = [];
    private readonly object _lock = new();

    public static bool NeedsRefresh(DateTimeOffset? lastFetched, DateTimeOffset now) =>
        lastFetched is not { } last || now - last >= RefreshInterval;

    public Task<CommunityResult<bool>> RefreshAsync(CommunityAccount account, CancellationToken cancellationToken)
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

    public async Task<bool> RunDailyAsync(CancellationToken cancellationToken)
    {
        var today = SignSchedule.ServerDay(time.GetUtcNow());
        if (GetLastDoneDay() is { } done && done >= today)
        {
            return false;
        }

        var allDone = true;
        var expiredUsers = new HashSet<string>();
        foreach (var account in accounts.GetAll().Where(a => !a.LoginExpired))
        {
            if (expiredUsers.Contains(account.UserId))
            {
                continue;
            }

            await delay(Gap, cancellationToken);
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
            settings.Set(lastDoneKey, today.ToString(DayFormat, CultureInfo.InvariantCulture));
        }

        return true;
    }

    private DateOnly? GetLastDoneDay() =>
        DateOnly.TryParseExact(settings.Get(lastDoneKey), DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;

    private async Task<CommunityResult<bool>> RunOnceAsync(string key, CommunityAccount account, CancellationToken cancellationToken)
    {
        try
        {
            var result = accounts.GetCredential(account.UserId) is { } credential
                ? await read(credential, new CommunityRole(account.UserId, account.RoleId, account.RoleName), cancellationToken)
                : CommunityResult<bool>.Fail(CommunityApiStatus.LoginExpired);
            if (result.Status == CommunityApiStatus.LoginExpired)
            {
                accounts.MarkLoginExpired(account.UserId);
                tokenCache.Invalidate(account.UserId);
            }

            return result;
        }
        finally
        {
            lock (_lock)
            {
                _running.Remove(key);
            }
        }
    }
}
