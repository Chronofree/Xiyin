namespace Xiyin.Core.Community;

public enum RoleSignOutcome
{
    Signed,

    AlreadySigned,

    LoginExpired,

    Failed,
}

public sealed record RoleSignResult(CommunityAccount Account, RoleSignOutcome Outcome, string Message);

public interface ICommunitySignService
{
    Task<IReadOnlyList<RoleSignResult>> RunAsync(CancellationToken cancellationToken = default);

    // 签到视图用：读本月签到状态，顺便合并签到记录
    Task<CommunityResult<SignStatus>> GetStatusAsync(CommunityAccount account, CancellationToken cancellationToken = default);

    // “立即签到”：只签这一个角色
    Task<RoleSignResult> SignOneAsync(CommunityAccount account, CancellationToken cancellationToken = default);
}

public sealed class CommunitySignService : ICommunitySignService
{
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(3);

    private readonly ICommunityAccountStore _accounts;
    private readonly ISignRecordStore _records;
    private readonly ICommunityApi _api;
    private readonly AccessTokenCache _tokens;
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public CommunitySignService(
        ICommunityAccountStore accounts,
        ISignRecordStore records,
        ICommunityApi api,
        AccessTokenCache tokens,
        TimeProvider time,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _accounts = accounts;
        _records = records;
        _api = api;
        _tokens = tokens;
        _time = time;
        _delay = delay ?? ((span, token) => Task.Delay(span, time, token));
    }

    public async Task<IReadOnlyList<RoleSignResult>> RunAsync(CancellationToken cancellationToken = default)
    {
        var results = new List<RoleSignResult>();
        var expiredUsers = new HashSet<string>();

        foreach (var account in _accounts.GetAll().Where(a => a.AutoSign && !a.LoginExpired))
        {
            if (expiredUsers.Contains(account.UserId))
            {
                results.Add(new RoleSignResult(account, RoleSignOutcome.LoginExpired, "登录已失效"));
                continue;
            }

            if (results.Count > 0)
            {
                await _delay(Gap, cancellationToken);
            }

            var result = await SignAsync(account, cancellationToken);
            if (result.Outcome == RoleSignOutcome.LoginExpired)
            {
                expiredUsers.Add(account.UserId);
                Expire(account.UserId);
            }

            results.Add(result);
        }

        return results;
    }

    public async Task<CommunityResult<SignStatus>> GetStatusAsync(CommunityAccount account, CancellationToken cancellationToken = default)
    {
        if (_accounts.GetCredential(account.UserId) is not { } credential)
        {
            Expire(account.UserId);
            return CommunityResult<SignStatus>.Fail(CommunityApiStatus.LoginExpired);
        }

        var role = new CommunityRole(account.UserId, account.RoleId, account.RoleName);
        var status = await _api.GetSignStatusAsync(credential, role, cancellationToken);
        if (status.Status == CommunityApiStatus.LoginExpired)
        {
            Expire(account.UserId);
            return status;
        }

        if (status.IsSuccess)
        {
            var history = await _api.GetSignRecordsAsync(credential, role, cancellationToken);
            if (history.IsSuccess && history.Value is { } records)
            {
                _records.Merge(role, records);
            }
        }

        return status;
    }

    public async Task<RoleSignResult> SignOneAsync(CommunityAccount account, CancellationToken cancellationToken = default)
    {
        var result = await SignAsync(account, cancellationToken);
        if (result.Outcome == RoleSignOutcome.LoginExpired)
        {
            Expire(account.UserId);
        }

        return result;
    }

    private void Expire(string userId)
    {
        _accounts.MarkLoginExpired(userId);
        _tokens.Invalidate(userId);
    }

    private async Task<RoleSignResult> SignAsync(CommunityAccount account, CancellationToken cancellationToken)
    {
        if (_accounts.GetCredential(account.UserId) is not { } credential)
        {
            return new RoleSignResult(account, RoleSignOutcome.LoginExpired, "无法读取登录信息");
        }

        var role = new CommunityRole(account.UserId, account.RoleId, account.RoleName);
        var status = await _api.GetSignStatusAsync(credential, role, cancellationToken);
        if (!status.IsSuccess || status.Value is null)
        {
            return Fail(account, status);
        }

        var outcome = RoleSignOutcome.AlreadySigned;
        if (!status.Value.SignedToday)
        {
            var month = SignSchedule.ServerMonth(_time.GetUtcNow());
            var signed = await _api.SignInAsync(credential, role, month, cancellationToken);
            if (!signed.IsSuccess)
            {
                return Fail(account, signed);
            }

            outcome = signed.Value == SignInOutcome.Signed ? RoleSignOutcome.Signed : RoleSignOutcome.AlreadySigned;
        }

        var history = await _api.GetSignRecordsAsync(credential, role, cancellationToken);
        if (history.IsSuccess && history.Value is { } records)
        {
            _records.Merge(role, records);
        }

        return new RoleSignResult(account, outcome, outcome == RoleSignOutcome.Signed ? "签到成功" : "今天已签到");
    }

    private static RoleSignResult Fail<T>(CommunityAccount account, CommunityResult<T> result) =>
        new(account,
            result.Status == CommunityApiStatus.LoginExpired ? RoleSignOutcome.LoginExpired : RoleSignOutcome.Failed,
            CommunityText.Describe(result));
}
