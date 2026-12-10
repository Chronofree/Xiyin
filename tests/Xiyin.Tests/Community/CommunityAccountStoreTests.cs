using Microsoft.Data.Sqlite;
using Xiyin.Core.Community;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class CommunityAccountStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 15, 0, 0, TimeSpan.FromHours(8));

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly PlainCredentialProtector _protector = new();
    private readonly SqliteCommunityAccountStore _store;

    public CommunityAccountStoreTests()
    {
        Directory.CreateDirectory(_root);
        _store = new SqliteCommunityAccountStore(new XiyinDatabase(Path.Combine(_root, "data.db")), _protector);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private static CommunityCredential Credential(string token) => new(token, "dev-" + token);

    private static CommunityRole[] Roles(string userId, params string[] roleIds) =>
        roleIds.Select(id => new CommunityRole(userId, id, "角色" + id)).ToArray();

    [Fact]
    public void 第一次登录_新增_第一个角色是主账号_默认自动签到()
    {
        Assert.Equal(SaveLoginResult.Added, _store.SaveLogin(Roles("u1", "r1"), Credential("t1"), Now));

        var account = Assert.Single(_store.GetAll());
        Assert.Equal("u1", account.UserId);
        Assert.Equal("r1", account.RoleId);
        Assert.Equal("角色r1", account.RoleName);
        Assert.True(account.IsMain);
        Assert.True(account.AutoSign);
        Assert.False(account.LoginExpired);
        Assert.Equal(Now.ToUnixTimeSeconds(), account.AddedAt.ToUnixTimeSeconds());
    }

    [Fact]
    public void 读回登录信息()
    {
        _store.SaveLogin(Roles("u1", "r1"), Credential("t1"), Now);

        Assert.Equal(Credential("t1"), _store.GetCredential("u1"));
        Assert.Null(_store.GetCredential("u2"));
    }

    [Fact]
    public void 登录信息解不开_返回null()
    {
        _store.SaveLogin(Roles("u1", "r1"), Credential("t1"), Now);
        _protector.Broken = true;

        Assert.Null(_store.GetCredential("u1"));
    }

    [Fact]
    public void 一个账号多个角色_只有第一个是主账号()
    {
        _store.SaveLogin(Roles("u1", "r1", "r2"), Credential("t1"), Now);

        var all = _store.GetAll();
        Assert.Equal(2, all.Count);
        Assert.Single(all, a => a.IsMain);
        Assert.Equal("r1", all[0].RoleId);
    }

    [Fact]
    public void 同一账号再次登录_更新登录信息和角色名_清除失效_不重复()
    {
        _store.SaveLogin(Roles("u1", "r1"), Credential("old"), Now);
        _store.MarkLoginExpired("u1");
        _store.SetAutoSign(_store.GetAll()[0].Id, false);

        var result = _store.SaveLogin([new CommunityRole("u1", "r1", "新名字")], Credential("new"), Now.AddDays(1));

        Assert.Equal(SaveLoginResult.Updated, result);
        var account = Assert.Single(_store.GetAll());
        Assert.Equal("新名字", account.RoleName);
        Assert.False(account.LoginExpired);
        Assert.False(account.AutoSign);
        Assert.Equal(Now.ToUnixTimeSeconds(), account.AddedAt.ToUnixTimeSeconds());
        Assert.Equal(Credential("new"), _store.GetCredential("u1"));
    }

    [Fact]
    public void 最多9个账号_第10个拒绝_已有账号仍可更新()
    {
        for (var i = 1; i <= 9; i++)
        {
            Assert.Equal(SaveLoginResult.Added, _store.SaveLogin(Roles("u" + i, "r" + i), Credential("t" + i), Now));
        }

        Assert.Equal(SaveLoginResult.TooManyAccounts, _store.SaveLogin(Roles("u10", "r10"), Credential("t10"), Now));
        Assert.Equal(SaveLoginResult.Updated, _store.SaveLogin(Roles("u1", "r1"), Credential("again"), Now));
        Assert.Equal(9, _store.GetAll().Count);
        Assert.Null(_store.GetCredential("u10"));
    }

    [Fact]
    public void 标记失效_只影响这个账号()
    {
        _store.SaveLogin(Roles("u1", "r1"), Credential("t1"), Now);
        _store.SaveLogin(Roles("u2", "r2"), Credential("t2"), Now.AddMinutes(1));

        _store.MarkLoginExpired("u2");

        var all = _store.GetAll();
        Assert.False(all.Single(a => a.UserId == "u1").LoginExpired);
        Assert.True(all.Single(a => a.UserId == "u2").LoginExpired);
    }

    [Fact]
    public void 改主账号_排在最前()
    {
        _store.SaveLogin(Roles("u1", "r1"), Credential("t1"), Now);
        _store.SaveLogin(Roles("u2", "r2"), Credential("t2"), Now.AddMinutes(1));
        var second = _store.GetAll().Single(a => a.UserId == "u2");

        _store.SetMain(second.Id);

        var all = _store.GetAll();
        Assert.Equal("u2", all[0].UserId);
        Assert.Single(all, a => a.IsMain);
    }

    [Fact]
    public void 改主账号_编号不存在_不变()
    {
        _store.SaveLogin(Roles("u1", "r1"), Credential("t1"), Now);

        _store.SetMain(9999);

        Assert.True(Assert.Single(_store.GetAll()).IsMain);
    }

    [Fact]
    public void 删除主账号_最早添加的其他账号成为主账号()
    {
        _store.SaveLogin(Roles("u1", "r1"), Credential("t1"), Now);
        _store.SaveLogin(Roles("u2", "r2", "r3"), Credential("t2"), Now.AddMinutes(1));

        Assert.Equal(1, _store.RemoveUser("u1"));

        var all = _store.GetAll();
        Assert.Equal(2, all.Count);
        Assert.True(all[0].IsMain);
        Assert.Equal("r2", all[0].RoleId);
        Assert.Null(_store.GetCredential("u1"));
    }

    [Fact]
    public void 角色列表为空或属于不同账号_抛出参数异常()
    {
        Assert.Throws<ArgumentException>(() => _store.SaveLogin([], Credential("t"), Now));
        Assert.Throws<ArgumentException>(() => _store.SaveLogin(
            [new CommunityRole("u1", "r1", "a"), new CommunityRole("u2", "r2", "b")], Credential("t"), Now));
    }
}
