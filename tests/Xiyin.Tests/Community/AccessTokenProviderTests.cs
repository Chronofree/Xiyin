using Xiyin.Core.Community;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class AccessTokenProviderTests
{
    private static readonly CommunityCredential Credential = new("t", "d");
    private static readonly CommunityRole Role = new("u1", "r1", "a");

    private readonly FakeCommunityApi _api = new();
    private readonly AccessTokenCache _cache = new(new ManualTimeProvider(DateTimeOffset.UnixEpoch));
    private readonly AccessTokenProvider _provider;

    public AccessTokenProviderTests() => _provider = new AccessTokenProvider(_api, _cache);

    [Fact]
    public async Task 第一次请求_之后用缓存()
    {
        var first = await _provider.GetAsync(Credential, Role);
        var second = await _provider.GetAsync(Credential, Role);

        Assert.Equal("at", first.Value!.Value);
        Assert.Equal("at", second.Value!.Value);
        Assert.Single(_api.Calls, "token:r1");
    }

    [Fact]
    public async Task 请求失败_不缓存()
    {
        _api.AccessToken = _ => CommunityResult<AccessToken>.Fail(CommunityApiStatus.LoginExpired, 220);

        var result = await _provider.GetAsync(Credential, Role);

        Assert.Equal(CommunityApiStatus.LoginExpired, result.Status);
        Assert.Null(_cache.Get(Role));
    }
}
