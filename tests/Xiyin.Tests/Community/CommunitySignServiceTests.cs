using Microsoft.Data.Sqlite;
using Xiyin.Core.Community;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class CommunitySignServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 3, 21, 10, 0, 0, TimeSpan.FromHours(8));

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly PlainCredentialProtector _protector = new();
    private readonly SqliteCommunityAccountStore _accounts;
    private readonly SqliteSignRecordStore _records;
    private readonly FakeCommunityApi _api = new();
    private readonly ManualTimeProvider _time = new(Now);
    private readonly AccessTokenCache _tokens;
    private readonly CommunitySignService _service;
    private int _delays;

    public CommunitySignServiceTests()
    {
        Directory.CreateDirectory(_root);
        var database = new XiyinDatabase(Path.Combine(_root, "data.db"));
        _accounts = new SqliteCommunityAccountStore(database, _protector);
        _records = new SqliteSignRecordStore(database);
        _tokens = new AccessTokenCache(_time);
        _service = new CommunitySignService(_accounts, _records, _api, _tokens, _time, (_, _) =>
        {
            _delays++;
            return Task.CompletedTask;
        });
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private void Login(string userId, params string[] roleIds) =>
        _accounts.SaveLogin(roleIds.Select(r => new CommunityRole(userId, r, "角色" + r)).ToList(), new CommunityCredential("t-" + userId, "d"), Now);

    private static SignRecord Record(string order) =>
        new(order, "3", "星声", 20, "", new DateTimeOffset(2026, 3, 21, 0, 10, 0, TimeSpan.FromHours(8)), 0);

    [Fact]
    public async Task 今天没签_签到_用东八区月份_然后保存记录()
    {
        Login("u1", "r1");
        _api.Records = _ => CommunityResult<IReadOnlyList<SignRecord>>.Ok(new[] { Record("o1") });

        var result = Assert.Single(await _service.RunAsync());

        Assert.Equal(RoleSignOutcome.Signed, result.Outcome);
        Assert.Equal(new[] { "status:r1", "sign:r1", "records:r1" }, _api.Calls);
        Assert.Equal(3, _api.LastMonth);
        Assert.Single(_records.GetAll("u1", "r1"));
    }

    [Fact]
    public async Task 今天已签_不再签到_仍保存记录()
    {
        Login("u1", "r1");
        _api.Status = _ => CommunityResult<SignStatus>.Ok(new SignStatus(true, 21, 0, []));

        var result = Assert.Single(await _service.RunAsync());

        Assert.Equal(RoleSignOutcome.AlreadySigned, result.Outcome);
        Assert.Equal(new[] { "status:r1", "records:r1" }, _api.Calls);
    }

    [Fact]
    public async Task 签到返回重复签到_算已签()
    {
        Login("u1", "r1");
        _api.Sign = _ => CommunityResult<SignInOutcome>.Ok(SignInOutcome.AlreadySigned);

        Assert.Equal(RoleSignOutcome.AlreadySigned, Assert.Single(await _service.RunAsync()).Outcome);
    }

    [Fact]
    public async Task 关闭自动签到和已失效的角色_跳过()
    {
        Login("u1", "r1", "r2");
        Login("u2", "r3");
        _accounts.SetAutoSign(_accounts.GetAll().Single(a => a.RoleId == "r2").Id, false);
        _accounts.MarkLoginExpired("u2");

        var results = await _service.RunAsync();

        Assert.Equal("r1", Assert.Single(results).Account.RoleId);
    }

    [Fact]
    public async Task 登录失效_标记账号_清掉访问令牌_同账号其他角色不再请求()
    {
        Login("u1", "r1", "r2");
        Login("u2", "r3");
        var role = new CommunityRole("u1", "r1", "角色r1");
        _tokens.Set(role, new AccessToken("at"));
        _api.Status = r => r.UserId == "u1"
            ? CommunityResult<SignStatus>.Fail(CommunityApiStatus.LoginExpired, 220, "请重新登录")
            : CommunityResult<SignStatus>.Ok(new SignStatus(false, 0, 0, []));

        var results = await _service.RunAsync();

        Assert.Equal(
            new[] { RoleSignOutcome.LoginExpired, RoleSignOutcome.LoginExpired, RoleSignOutcome.Signed },
            results.Select(r => r.Outcome));
        Assert.DoesNotContain("status:r2", _api.Calls);
        Assert.True(_accounts.GetAll().Where(a => a.UserId == "u1").All(a => a.LoginExpired));
        Assert.Null(_tokens.Get(role));
    }

    [Fact]
    public async Task 网络失败_记为失败_继续下一个账号()
    {
        Login("u1", "r1");
        Login("u2", "r2");
        _api.Status = r => r.UserId == "u1"
            ? CommunityResult<SignStatus>.Fail(CommunityApiStatus.Timeout)
            : CommunityResult<SignStatus>.Ok(new SignStatus(false, 0, 0, []));

        var results = await _service.RunAsync();

        Assert.Equal(RoleSignOutcome.Failed, results[0].Outcome);
        Assert.Equal("请求超时", results[0].Message);
        Assert.Equal(RoleSignOutcome.Signed, results[1].Outcome);
        Assert.False(_accounts.GetAll().Single(a => a.UserId == "u1").LoginExpired);
    }

    [Fact]
    public async Task 签到失败_不再读记录()
    {
        Login("u1", "r1");
        _api.Sign = _ => CommunityResult<SignInOutcome>.Fail(CommunityApiStatus.ServerError, 500, "系统繁忙");

        var result = Assert.Single(await _service.RunAsync());

        Assert.Equal(RoleSignOutcome.Failed, result.Outcome);
        Assert.Equal("系统繁忙", result.Message);
        Assert.DoesNotContain("records:r1", _api.Calls);
    }

    [Fact]
    public async Task 登录信息解不开_算失效_不发请求()
    {
        Login("u1", "r1");
        _protector.Broken = true;

        var result = Assert.Single(await _service.RunAsync());

        Assert.Equal(RoleSignOutcome.LoginExpired, result.Outcome);
        Assert.Empty(_api.Calls);
        Assert.True(Assert.Single(_accounts.GetAll()).LoginExpired);
    }

    [Fact]
    public async Task 角色之间等一下_第一个之前不等()
    {
        Login("u1", "r1", "r2");
        Login("u2", "r3");

        await _service.RunAsync();

        Assert.Equal(2, _delays);
    }

    [Fact]
    public async Task 没有账号_什么都不做()
    {
        Assert.Empty(await _service.RunAsync());
        Assert.Empty(_api.Calls);
    }

    [Fact]
    public async Task 读签到状态_顺便保存记录_不签到()
    {
        Login("u1", "r1");
        _api.Records = _ => CommunityResult<IReadOnlyList<SignRecord>>.Ok(new[] { Record("o1") });

        var status = await _service.GetStatusAsync(_accounts.GetAll()[0]);

        Assert.True(status.IsSuccess);
        Assert.Equal(new[] { "status:r1", "records:r1" }, _api.Calls);
        Assert.Single(_records.GetAll("u1", "r1"));
    }

    [Fact]
    public async Task 读签到状态时登录失效_标记账号_不读记录()
    {
        Login("u1", "r1");
        _api.Status = _ => CommunityResult<SignStatus>.Fail(CommunityApiStatus.LoginExpired, 220);

        var status = await _service.GetStatusAsync(_accounts.GetAll()[0]);

        Assert.Equal(CommunityApiStatus.LoginExpired, status.Status);
        Assert.Equal(new[] { "status:r1" }, _api.Calls);
        Assert.True(_accounts.GetAll()[0].LoginExpired);
    }

    [Fact]
    public async Task 立即签到_只签这一个角色_不看自动签到开关()
    {
        Login("u1", "r1", "r2");
        var second = _accounts.GetAll()[1];
        _accounts.SetAutoSign(second.Id, false);

        var result = await _service.SignOneAsync(second);

        Assert.Equal(RoleSignOutcome.Signed, result.Outcome);
        Assert.Equal(new[] { "status:r2", "sign:r2", "records:r2" }, _api.Calls);
    }

    [Fact]
    public async Task 立即签到时登录失效_标记账号()
    {
        Login("u1", "r1");
        _api.Sign = _ => CommunityResult<SignInOutcome>.Fail(CommunityApiStatus.LoginExpired, 220);

        var result = await _service.SignOneAsync(_accounts.GetAll()[0]);

        Assert.Equal(RoleSignOutcome.LoginExpired, result.Outcome);
        Assert.True(_accounts.GetAll()[0].LoginExpired);
    }
}
