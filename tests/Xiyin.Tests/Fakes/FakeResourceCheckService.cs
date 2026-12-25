using Xiyin.Core.Resource;

namespace Xiyin.Tests.Fakes;

// 结果由测试指定的检查更新服务
public sealed class FakeResourceCheckService : IResourceCheckService
{
    public event Action? Completed;

    public ResourceCheckResult? Last { get; set; }

    public bool LastFailed { get; private set; }

    // CheckAsync 是否成功
    public bool Succeeds { get; set; }

    public bool Stale { get; set; }

    public int Calls { get; private set; }

    public bool NeedsCheck(TimeSpan maxAge) => Stale;

    public Task<ResourceCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        Calls++;
        return Task.FromResult(Finish(Succeeds));
    }

    public ResourceCheckResult Finish(bool success) => Finish(new ResourceCheckResult(
        success ? ResourceCheckState.UpToDate : ResourceCheckState.Failed, DateTimeOffset.UnixEpoch));

    // 与真的服务一样，失败时保留上次的结果
    public ResourceCheckResult Finish(ResourceCheckResult result)
    {
        LastFailed = result.State == ResourceCheckState.Failed;
        Last = LastFailed ? Last ?? result : result;
        Completed?.Invoke();
        return result;
    }
}
