namespace Xiyin.Core.Community;

public sealed class AccessTokenProvider(ICommunityApi api, AccessTokenCache cache)
{
    public async Task<CommunityResult<AccessToken>> GetAsync(
        CommunityCredential credential, CommunityRole role, CancellationToken cancellationToken = default)
    {
        if (cache.Get(role) is { } cached)
        {
            return CommunityResult<AccessToken>.Ok(cached);
        }

        var result = await api.RequestAccessTokenAsync(credential, role, cancellationToken);
        if (result.IsSuccess && result.Value is { } token)
        {
            cache.Set(role, token);
        }

        return result;
    }

    // 访问令牌可能过期：失效时换一个新的再试一次
    public async Task<CommunityResult<T>> WithTokenAsync<T>(
        CommunityCredential credential,
        CommunityRole role,
        Func<AccessToken, Task<CommunityResult<T>>> call,
        CancellationToken cancellationToken = default)
    {
        for (var attempt = 0; ; attempt++)
        {
            var token = await GetAsync(credential, role, cancellationToken);
            if (!token.IsSuccess || token.Value is null)
            {
                return CommunityResult<T>.Fail(token.Status, token.Code, token.Message);
            }

            var result = await call(token.Value);
            if (result.Status != CommunityApiStatus.LoginExpired || attempt > 0)
            {
                return result;
            }

            cache.Invalidate(role.UserId);
        }
    }
}
