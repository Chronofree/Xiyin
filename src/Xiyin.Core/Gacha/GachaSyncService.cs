using Xiyin.Core.Storage;

namespace Xiyin.Core.Gacha;

public sealed record GachaSyncResult(
    bool Succeeded,
    string PlayerId,
    int Added,
    IReadOnlyDictionary<int, int> Fetched,
    int? FailedPoolType = null,
    GachaApiResult? Failure = null,
    GachaAdjustment? Adjustment = null);

public interface IGachaSyncService
{
    GachaLink? GetSavedLink();

    Task<GachaSyncResult> SyncAsync(GachaLink link, IProgress<int>? progress = null, CancellationToken cancellationToken = default);
}

public sealed class GachaSyncService(
    IGachaApi api,
    IGachaRecordStore store,
    ISettingStore settings,
    IGachaCatalogProvider catalog,
    TimeProvider time,
    TimeSpan? requestGap = null) : IGachaSyncService
{
    public const int FirstPoolType = 1;
    public const int LastPoolType = 13;

    public static readonly TimeSpan DefaultRequestGap = TimeSpan.FromMilliseconds(500);

    private readonly TimeSpan _gap = requestGap ?? DefaultRequestGap;

    public GachaLink? GetSavedLink() =>
        settings.Get(SettingKeys.GachaLastLink) is { } url ? GachaLinkParser.Parse(url) : null;

    public async Task<GachaSyncResult> SyncAsync(
        GachaLink link, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        var records = new List<GachaRecord>();
        var fetched = new Dictionary<int, int>();

        for (var poolType = FirstPoolType; poolType <= LastPoolType; poolType++)
        {
            if (poolType > FirstPoolType && _gap > TimeSpan.Zero)
            {
                await Task.Delay(_gap, cancellationToken);
            }

            var result = await api.QueryAsync(link, poolType, cancellationToken);
            progress?.Report(poolType);

            if (result.Status != GachaApiStatus.Success)
            {
                return new GachaSyncResult(false, link.PlayerId, 0, fetched, poolType, result);
            }

            var assigned = GachaRecordIds.Assign(link.PlayerId, poolType, result.Items);
            records.AddRange(assigned);
            fetched[poolType] = assigned.Count;
        }

        // 接口返回的从最早一条起没有遗漏
        var adjustment = new GachaReconciler(catalog.Catalog).Reconcile(store.GetAll(link.PlayerId), records, complete: true);
        var added = store.Merge(records, adjustment);
        settings.Set(SettingKeys.GachaLastLink, link.Url);
        new GachaUpdateTimes(settings).Set(link.PlayerId, time.GetUtcNow());
        return new GachaSyncResult(true, link.PlayerId, added, fetched, Adjustment: adjustment);
    }
}