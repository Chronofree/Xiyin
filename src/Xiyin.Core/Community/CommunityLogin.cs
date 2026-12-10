namespace Xiyin.Core.Community;

public enum LoginOutcomeKind
{
    Added,
    Updated,
    TooManyAccounts,
    NoRoles,
    InvalidInput,
    Failed,
}

public sealed record LoginOutcome(LoginOutcomeKind Kind, IReadOnlyList<CommunityRole> Roles, string Message)
{
    public bool IsSaved => Kind is LoginOutcomeKind.Added or LoginOutcomeKind.Updated;

    public static LoginOutcome Fail(LoginOutcomeKind kind, string message) => new(kind, Array.Empty<CommunityRole>(), message);
}

public interface ICommunityLogin
{
    Task<CommunityResult<bool>> SendSmsCodeAsync(string mobile, string captchaResult);

    Task<LoginOutcome> LoginWithSmsAsync(string mobile, string code);

    Task<LoginOutcome> SaveManualAsync(string token, string deviceId);
}

// 短信登录和手动填写：先读出绑定的角色，读到了才保存
public sealed class CommunityLogin(ICommunityApi api, ICommunityAccountStore accounts, TimeProvider time) : ICommunityLogin
{
    public Task<CommunityResult<bool>> SendSmsCodeAsync(string mobile, string captchaResult) =>
        api.SendSmsCodeAsync(mobile.Trim(), captchaResult);

    public async Task<LoginOutcome> LoginWithSmsAsync(string mobile, string code)
    {
        mobile = mobile.Trim();
        code = code.Trim();
        if (!CommunityApi.IsValidMobile(mobile) || code.Length == 0)
        {
            return LoginOutcome.Fail(LoginOutcomeKind.InvalidInput, "请填写手机号和短信验证码。");
        }

        var login = await api.LoginAsync(mobile, code, CommunityApi.NewDeviceId());
        if (!login.IsSuccess || login.Value is not { } credential)
        {
            return LoginOutcome.Fail(LoginOutcomeKind.Failed, "登录失败：" + CommunityText.Describe(login) + "。");
        }

        return await SaveAsync(credential);
    }

    public async Task<LoginOutcome> SaveManualAsync(string token, string deviceId)
    {
        token = token.Trim();
        deviceId = deviceId.Trim();
        if (token.Length == 0 || deviceId.Length == 0)
        {
            return LoginOutcome.Fail(LoginOutcomeKind.InvalidInput, "请填写 token 和设备码。");
        }

        if (token.Any(char.IsWhiteSpace) || deviceId.Any(char.IsWhiteSpace))
        {
            return LoginOutcome.Fail(LoginOutcomeKind.InvalidInput, "token 或设备码中间有空格或换行，请检查是否复制完整。");
        }

        return await SaveAsync(new CommunityCredential(token, deviceId));
    }

    private async Task<LoginOutcome> SaveAsync(CommunityCredential credential)
    {
        var roles = await api.GetRolesAsync(credential);
        if (!roles.IsSuccess || roles.Value is not { } list)
        {
            var reason = roles.Status == CommunityApiStatus.LoginExpired
                ? "这组登录信息已失效，或者 token 和设备码不是同一组。"
                : "读取角色失败：" + CommunityText.Describe(roles) + "。";
            return LoginOutcome.Fail(LoginOutcomeKind.Failed, reason);
        }

        if (list.Count == 0)
        {
            return LoginOutcome.Fail(LoginOutcomeKind.NoRoles, "这个账号没有绑定鸣潮角色，没有保存。");
        }

        return accounts.SaveLogin(list, credential, time.GetUtcNow()) switch
        {
            SaveLoginResult.Added => new LoginOutcome(LoginOutcomeKind.Added, list, $"已添加 {list.Count} 个角色：{string.Join("、", list.Select(r => r.RoleName))}。"),
            SaveLoginResult.Updated => new LoginOutcome(LoginOutcomeKind.Updated, list, "已更新这个账号的登录信息。"),
            _ => LoginOutcome.Fail(LoginOutcomeKind.TooManyAccounts, $"最多保存 {SqliteCommunityAccountStore.MaxAccounts} 个账号，请先退出一个再添加。"),
        };
    }
}
