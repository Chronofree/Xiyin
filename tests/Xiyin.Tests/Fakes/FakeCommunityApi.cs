using Xiyin.Core.Community;

namespace Xiyin.Tests.Fakes;

public sealed class FakeCommunityApi : ICommunityApi
{
    public List<string> Calls { get; } = [];

    public Func<CommunityRole, CommunityResult<SignStatus>> Status { get; set; } =
        _ => CommunityResult<SignStatus>.Ok(new SignStatus(false, 0, 0, []));

    public Func<CommunityRole, CommunityResult<SignInOutcome>> Sign { get; set; } =
        _ => CommunityResult<SignInOutcome>.Ok(SignInOutcome.Signed);

    public Func<CommunityRole, CommunityResult<IReadOnlyList<SignRecord>>> Records { get; set; } =
        _ => CommunityResult<IReadOnlyList<SignRecord>>.Ok(Array.Empty<SignRecord>());

    public Func<CommunityRole, CommunityResult<AccessToken>> AccessToken { get; set; } =
        _ => CommunityResult<AccessToken>.Ok(new AccessToken("at"));

    public Func<CommunityRole, CommunityResult<bool>> Refresh { get; set; } =
        _ => CommunityResult<bool>.Ok(true);

    public Func<CommunityRole, CommunityResult<string>> Daily { get; set; } =
        _ => CommunityResult<string>.Fail(CommunityApiStatus.InvalidResponse);

    public Func<CommunityRole, CommunityResult<string>> Base { get; set; } =
        _ => CommunityResult<string>.Fail(CommunityApiStatus.InvalidResponse);

    public Func<CommunityRole, TowerKind, CommunityResult<string>> Tower { get; set; } =
        (_, _) => CommunityResult<string>.Fail(CommunityApiStatus.InvalidResponse);

    public Func<CommunityResult<string>> BriefingPeriods { get; set; } =
        () => CommunityResult<string>.Fail(CommunityApiStatus.InvalidResponse);

    public Func<CommunityRole, BriefingKind, int, CommunityResult<string>> Briefing { get; set; } =
        (_, _, _) => CommunityResult<string>.Fail(CommunityApiStatus.InvalidResponse);

    public Func<CommunityCredential, CommunityResult<IReadOnlyList<CommunityRole>>> Roles { get; set; } =
        _ => CommunityResult<IReadOnlyList<CommunityRole>>.Fail(CommunityApiStatus.InvalidResponse);

    public Func<string, string, CommunityResult<CommunityCredential>> Login { get; set; } =
        (_, _) => CommunityResult<CommunityCredential>.Fail(CommunityApiStatus.InvalidResponse);

    public int? LastMonth { get; private set; }

    public string? LastDeviceId { get; private set; }

    public CommunityCredential? LastRolesCredential { get; private set; }

    public string? LastAccessToken { get; private set; }

    public Task<CommunityResult<SignStatus>> GetSignStatusAsync(CommunityCredential credential, CommunityRole role, CancellationToken cancellationToken = default)
    {
        Calls.Add("status:" + role.RoleId);
        return Task.FromResult(Status(role));
    }

    public Task<CommunityResult<SignInOutcome>> SignInAsync(CommunityCredential credential, CommunityRole role, int month, CancellationToken cancellationToken = default)
    {
        Calls.Add("sign:" + role.RoleId);
        LastMonth = month;
        return Task.FromResult(Sign(role));
    }

    public Task<CommunityResult<IReadOnlyList<SignRecord>>> GetSignRecordsAsync(CommunityCredential credential, CommunityRole role, CancellationToken cancellationToken = default)
    {
        Calls.Add("records:" + role.RoleId);
        return Task.FromResult(Records(role));
    }

    public Task<CommunityResult<IReadOnlyList<CommunityRole>>> GetRolesAsync(CommunityCredential credential, CancellationToken cancellationToken = default)
    {
        Calls.Add("roles");
        LastRolesCredential = credential;
        return Task.FromResult(Roles(credential));
    }

    public Task<CommunityResult<AccessToken>> RequestAccessTokenAsync(CommunityCredential credential, CommunityRole role, CancellationToken cancellationToken = default)
    {
        Calls.Add("token:" + role.RoleId);
        return Task.FromResult(AccessToken(role));
    }

    public Task<CommunityResult<bool>> RefreshGameDataAsync(CommunityCredential credential, CommunityRole role, AccessToken token, CancellationToken cancellationToken = default)
    {
        Calls.Add("refresh:" + role.RoleId);
        LastAccessToken = token.Value;
        return Task.FromResult(Refresh(role));
    }

    public Task<CommunityResult<string>> GetDailyDataAsync(CommunityCredential credential, CommunityRole role, AccessToken token, CancellationToken cancellationToken = default)
    {
        Calls.Add("daily:" + role.RoleId);
        LastAccessToken = token.Value;
        return Task.FromResult(Daily(role));
    }

    public Task<CommunityResult<string>> GetBaseDataAsync(CommunityCredential credential, CommunityRole role, AccessToken token, CancellationToken cancellationToken = default)
    {
        Calls.Add("base:" + role.RoleId);
        LastAccessToken = token.Value;
        return Task.FromResult(Base(role));
    }

    public Task<CommunityResult<string>> GetTowerDataAsync(CommunityCredential credential, CommunityRole role, AccessToken token, TowerKind kind, CancellationToken cancellationToken = default)
    {
        Calls.Add($"tower:{TowerKinds.Key(kind)}:{role.RoleId}");
        LastAccessToken = token.Value;
        return Task.FromResult(Tower(role, kind));
    }

    public Task<CommunityResult<string>> GetBriefingPeriodsAsync(CommunityCredential credential, CancellationToken cancellationToken = default)
    {
        Calls.Add("periods");
        return Task.FromResult(BriefingPeriods());
    }

    public Task<CommunityResult<string>> GetBriefingAsync(CommunityCredential credential, CommunityRole role, AccessToken token, BriefingKind kind, int period, CancellationToken cancellationToken = default)
    {
        Calls.Add($"briefing:{BriefingKinds.Key(kind)}:{period}:{role.RoleId}");
        LastAccessToken = token.Value;
        return Task.FromResult(Briefing(role, kind, period));
    }

    public Task<CommunityResult<bool>> SendSmsCodeAsync(string mobile, string captchaResult, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<CommunityResult<CommunityCredential>> LoginAsync(string mobile, string smsCode, string deviceId, CancellationToken cancellationToken = default)
    {
        Calls.Add("login");
        LastDeviceId = deviceId;
        return Task.FromResult(Login(mobile, smsCode));
    }
}
