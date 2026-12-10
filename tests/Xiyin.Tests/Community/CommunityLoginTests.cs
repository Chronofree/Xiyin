using Microsoft.Data.Sqlite;
using Xiyin.Core.Community;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class CommunityLoginTests : IDisposable
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1795156615);
    private static readonly CommunityRole RoleA = new("u1", "r1", "漂泊者");
    private static readonly CommunityRole RoleB = new("u1", "r2", "小号");

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly SqliteCommunityAccountStore _accounts;
    private readonly FakeCommunityApi _api = new();
    private readonly CommunityLogin _login;

    public CommunityLoginTests()
    {
        Directory.CreateDirectory(_root);
        _accounts = new SqliteCommunityAccountStore(new XiyinDatabase(Path.Combine(_root, "data.db")), new PlainCredentialProtector());
        _login = new CommunityLogin(_api, _accounts, new ManualTimeProvider(Now));
        _api.Login = (_, _) => CommunityResult<CommunityCredential>.Ok(new CommunityCredential("t", "d"));
        _api.Roles = _ => CommunityResult<IReadOnlyList<CommunityRole>>.Ok(new[] { RoleA, RoleB });
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task 短信登录_读角色后保存_设备码自己生成()
    {
        var outcome = await _login.LoginWithSmsAsync(" 13800138000 ", " 123456 ");

        Assert.Equal(LoginOutcomeKind.Added, outcome.Kind);
        Assert.True(outcome.IsSaved);
        Assert.Equal("已添加 2 个角色：漂泊者、小号。", outcome.Message);
        Assert.Equal(new[] { "login", "roles" }, _api.Calls);
        Assert.Equal(32, _api.LastDeviceId!.Length);
        Assert.Equal(2, _accounts.GetAll().Count);
    }

    [Fact]
    public async Task 短信登录_手机号或验证码不对_不发请求()
    {
        Assert.Equal(LoginOutcomeKind.InvalidInput, (await _login.LoginWithSmsAsync("1380013", "123456")).Kind);
        Assert.Equal(LoginOutcomeKind.InvalidInput, (await _login.LoginWithSmsAsync("13800138000", " ")).Kind);
        Assert.Empty(_api.Calls);
    }

    [Fact]
    public async Task 短信登录失败_写明原因_不保存()
    {
        _api.Login = (_, _) => CommunityResult<CommunityCredential>.Fail(CommunityApiStatus.ServerError, 100, "验证码错误");

        var outcome = await _login.LoginWithSmsAsync("13800138000", "000000");

        Assert.Equal(LoginOutcomeKind.Failed, outcome.Kind);
        Assert.Equal("登录失败：验证码错误。", outcome.Message);
        Assert.Empty(_accounts.GetAll());
    }

    [Fact]
    public async Task 手动填写_去掉首尾空白后保存()
    {
        var outcome = await _login.SaveManualAsync("  tok\n", "\tdev ");

        Assert.True(outcome.IsSaved);
        Assert.Equal(new CommunityCredential("tok", "dev"), _api.LastRolesCredential);
        Assert.Equal(new CommunityCredential("tok", "dev"), _accounts.GetCredential("u1"));
        Assert.DoesNotContain("login", _api.Calls);
    }

    [Fact]
    public async Task 手动填写_空的或中间有空白_不发请求()
    {
        Assert.Equal(LoginOutcomeKind.InvalidInput, (await _login.SaveManualAsync("", "dev")).Kind);
        Assert.Equal(LoginOutcomeKind.InvalidInput, (await _login.SaveManualAsync("to k", "dev")).Kind);
        Assert.Equal(LoginOutcomeKind.InvalidInput, (await _login.SaveManualAsync("tok", "de\nv")).Kind);
        Assert.Empty(_api.Calls);
    }

    [Fact]
    public async Task 读角色时登录失效_提示不是同一组_不保存()
    {
        _api.Roles = _ => CommunityResult<IReadOnlyList<CommunityRole>>.Fail(CommunityApiStatus.LoginExpired, 220);

        var outcome = await _login.SaveManualAsync("tok", "dev");

        Assert.Equal(LoginOutcomeKind.Failed, outcome.Kind);
        Assert.Contains("不是同一组", outcome.Message);
        Assert.Empty(_accounts.GetAll());
    }

    [Fact]
    public async Task 没有绑定角色_不保存()
    {
        _api.Roles = _ => CommunityResult<IReadOnlyList<CommunityRole>>.Ok(Array.Empty<CommunityRole>());

        var outcome = await _login.SaveManualAsync("tok", "dev");

        Assert.Equal(LoginOutcomeKind.NoRoles, outcome.Kind);
        Assert.Empty(_accounts.GetAll());
    }

    [Fact]
    public async Task 同一账号再次登录_更新()
    {
        await _login.SaveManualAsync("tok", "dev");

        var outcome = await _login.SaveManualAsync("tok2", "dev2");

        Assert.Equal(LoginOutcomeKind.Updated, outcome.Kind);
        Assert.Equal(new CommunityCredential("tok2", "dev2"), _accounts.GetCredential("u1"));
    }

    [Fact]
    public async Task 已有9个账号_第10个拒绝()
    {
        for (var i = 0; i < SqliteCommunityAccountStore.MaxAccounts; i++)
        {
            _accounts.SaveLogin([new CommunityRole($"x{i}", $"y{i}", "n")], new CommunityCredential("t", "d"), Now);
        }

        var outcome = await _login.SaveManualAsync("tok", "dev");

        Assert.Equal(LoginOutcomeKind.TooManyAccounts, outcome.Kind);
        Assert.False(outcome.IsSaved);
        Assert.Empty(outcome.Roles);
    }
}
