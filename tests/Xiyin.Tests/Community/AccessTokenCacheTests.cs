using Xiyin.Core.Community;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class AccessTokenCacheTests
{
    private static readonly CommunityRole RoleA = new("u1", "r1", "a");
    private static readonly CommunityRole RoleB = new("u1", "r2", "b");
    private static readonly CommunityRole RoleC = new("u2", "r3", "c");

    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 11, 20, 7, 0, 0, TimeSpan.Zero));
    private readonly AccessTokenCache _cache;

    public AccessTokenCacheTests() => _cache = new AccessTokenCache(_time);

    [Fact]
    public void 没取过_返回null()
    {
        Assert.Null(_cache.Get(RoleA));
    }

    [Fact]
    public void 有效期内_返回缓存()
    {
        _cache.Set(RoleA, new AccessToken("t"));
        _time.Now += AccessTokenCache.Lifetime - TimeSpan.FromSeconds(1);

        Assert.Equal("t", _cache.Get(RoleA)!.Value);
    }

    [Fact]
    public void 超过有效期_返回null()
    {
        _cache.Set(RoleA, new AccessToken("t"));
        _time.Now += AccessTokenCache.Lifetime;

        Assert.Null(_cache.Get(RoleA));
    }

    [Fact]
    public void 按角色分开存()
    {
        _cache.Set(RoleA, new AccessToken("a"));

        Assert.Null(_cache.Get(RoleB));
    }

    [Fact]
    public void 作废一个账号_它的角色都清掉_其他账号不受影响()
    {
        _cache.Set(RoleA, new AccessToken("a"));
        _cache.Set(RoleB, new AccessToken("b"));
        _cache.Set(RoleC, new AccessToken("c"));

        _cache.Invalidate("u1");

        Assert.Null(_cache.Get(RoleA));
        Assert.Null(_cache.Get(RoleB));
        Assert.Equal("c", _cache.Get(RoleC)!.Value);
    }
}
