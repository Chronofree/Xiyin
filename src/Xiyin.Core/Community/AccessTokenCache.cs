namespace Xiyin.Core.Community;

public sealed class AccessTokenCache(TimeProvider time)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(55);

    private readonly Dictionary<(string UserId, string RoleId), (AccessToken Token, DateTimeOffset FetchedAt)> _tokens = new();
    private readonly Lock _lock = new();

    public AccessToken? Get(CommunityRole role)
    {
        lock (_lock)
        {
            return _tokens.TryGetValue((role.UserId, role.RoleId), out var entry)
                && time.GetUtcNow() - entry.FetchedAt < Lifetime
                ? entry.Token
                : null;
        }
    }

    public void Set(CommunityRole role, AccessToken token)
    {
        lock (_lock)
        {
            _tokens[(role.UserId, role.RoleId)] = (token, time.GetUtcNow());
        }
    }

    public void Invalidate(string userId)
    {
        lock (_lock)
        {
            foreach (var key in _tokens.Keys.Where(k => k.UserId == userId).ToList())
            {
                _tokens.Remove(key);
            }
        }
    }
}
