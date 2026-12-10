namespace Xiyin.Core.Community;

// Result 为 null 表示开始刷新，否则为刷新结果
public sealed record GameDataRefreshEvent(string AccountKey, CommunityResult<GameDataSnapshot>? Result);

public interface IGameDataRefresher
{
    // 在调用方线程（开始）或后台线程（结束）触发
    event EventHandler<GameDataRefreshEvent>? Changed;

    bool IsRefreshing(CommunityAccount account);

    Task<CommunityResult<GameDataSnapshot>> RefreshAsync(CommunityAccount account);

    // 登录失效或 10 分钟内刷新过时不刷新，返回 null
    Task<CommunityResult<GameDataSnapshot>?> RefreshIfStaleAsync(CommunityAccount account);
}

// 同一个角色同时只刷新一次，各处共用结果
public sealed class GameDataRefresher(ICommunityDataService data, TimeProvider time) : IGameDataRefresher
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, Task<CommunityResult<GameDataSnapshot>>> _running = [];

    public event EventHandler<GameDataRefreshEvent>? Changed;

    public bool IsRefreshing(CommunityAccount account)
    {
        lock (_lock)
        {
            return _running.ContainsKey(CommunityViewSettings.KeyOf(account));
        }
    }

    public Task<CommunityResult<GameDataSnapshot>> RefreshAsync(CommunityAccount account)
    {
        var key = CommunityViewSettings.KeyOf(account);
        var completion = new TaskCompletionSource<CommunityResult<GameDataSnapshot>>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lock)
        {
            if (_running.TryGetValue(key, out var running))
            {
                return running;
            }

            _running[key] = completion.Task;
        }

        Changed?.Invoke(this, new GameDataRefreshEvent(key, null));
        _ = RunAsync(account, key, completion);
        return completion.Task;
    }

    public async Task<CommunityResult<GameDataSnapshot>?> RefreshIfStaleAsync(CommunityAccount account)
    {
        if (account.LoginExpired)
        {
            return null;
        }

        if (!IsRefreshing(account) && !data.NeedsRefresh(account, time.GetUtcNow()))
        {
            return null;
        }

        return await RefreshAsync(account);
    }

    private async Task RunAsync(CommunityAccount account, string key, TaskCompletionSource<CommunityResult<GameDataSnapshot>> completion)
    {
        CommunityResult<GameDataSnapshot> result;
        try
        {
            result = await Task.Run(() => data.RefreshAsync(account));
        }
        catch (Exception e)
        {
            result = CommunityResult<GameDataSnapshot>.Fail(CommunityApiStatus.InvalidResponse, message: e.Message);
        }

        lock (_lock)
        {
            _running.Remove(key);
        }

        Changed?.Invoke(this, new GameDataRefreshEvent(key, result));
        completion.SetResult(result);
    }
}

public static class MainAccount
{
    // 主账号；没有标记时用第一个
    public static CommunityAccount? Find(IReadOnlyList<CommunityAccount> accounts) =>
        accounts.FirstOrDefault(a => a.IsMain) ?? (accounts.Count > 0 ? accounts[0] : null);
}
