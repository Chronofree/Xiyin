using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Fakes;

// 没设置结果的链接：拉取成功，没有记录
public sealed class FakeGachaSyncService : IGachaSyncService
{
    public Dictionary<string, GachaSyncResult> Results { get; } = [];

    public List<GachaLink> Used { get; } = [];

    public GachaLink? Saved { get; set; }

    public TaskCompletionSource? Gate { get; set; }

    public Exception? Error { get; set; }

    public GachaLink? GetSavedLink() => Saved;

    public async Task<GachaSyncResult> SyncAsync(GachaLink link, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        Used.Add(link);
        if (Gate is not null)
        {
            await Gate.Task;
        }

        if (Error is not null)
        {
            throw Error;
        }

        var result = Results.GetValueOrDefault(link.Url) ?? new GachaSyncResult(true, link.PlayerId, 0, new Dictionary<int, int>());
        var last = result.Succeeded ? 13 : result.FailedPoolType ?? 0;
        for (var pool = 1; pool <= last; pool++)
        {
            progress?.Report(pool);
        }

        return result;
    }
}
