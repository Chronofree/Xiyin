using Microsoft.Data.Sqlite;
using Xiyin.Core.Common;

namespace Xiyin.Core.Gacha;

public interface IGachaSheetImporter
{
    // 只读取和计算，不写入
    GachaCompletionPlan Prepare(string playerId, string path);

    GachaImportOutcome Apply(GachaCompletionPlan plan);
}

public sealed class GachaSheetImporter(
    IGachaRecordStore store,
    IGachaCatalogProvider catalog,
    TimeProvider time,
    Random? random = null) : IGachaSheetImporter
{
    public GachaCompletionPlan Prepare(string playerId, string path)
    {
        byte[] bytes;
        try
        {
            bytes = SharedFile.ReadAllBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new GachaCompletionPlan(GachaCompletionKind.Unreadable, playerId, [], Error: e.Message);
        }

        // 物品名单用全部账号的记录
        var all = store.GetPlayerIds().SelectMany(store.GetAll).ToList();
        var completion = new GachaCompletion(
            playerId, new GachaItems(all), catalog.Catalog.StandardFiveStars, time.GetUtcNow(), random ?? Random.Shared);
        return completion.Plan(
            all.Where(r => r.PlayerId == playerId).ToList(), GachaSheetReader.Read(bytes, catalog.Catalog));
    }

    public GachaImportOutcome Apply(GachaCompletionPlan plan)
    {
        try
        {
            var added = store.Merge(plan.Records);
            return new GachaImportOutcome(
                GachaImportKind.Imported, [new GachaExchangePlayer(plan.PlayerId, plan.Records)], added);
        }
        catch (SqliteException e)
        {
            return new GachaImportOutcome(GachaImportKind.Failed, [], Error: e.Message);
        }
    }
}
