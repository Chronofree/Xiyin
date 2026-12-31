using System.Reflection;
using System.Text;
using Microsoft.Data.Sqlite;
using Xiyin.Core.Common;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Gacha;

public enum GachaExportKind
{
    Exported,

    NoRecords,

    Failed,
}

public sealed record GachaExportOutcome(GachaExportKind Kind, int Count = 0, string? Path = null, string? Error = null);

public enum GachaImportKind
{
    Imported,

    Unreadable,

    Invalid,

    Failed,
}

public sealed record GachaImportOutcome(
    GachaImportKind Kind,
    IReadOnlyList<GachaExchangePlayer> Players,
    int Added = 0,
    GachaExchangeParseResult? Parse = null,
    string? Error = null,
    GachaAdjustment? Adjustment = null,
    int SkippedCompleted = 0)
{
    public int InFile => Players.Sum(p => p.Records.Count);
}

public sealed record GachaDeleteOutcome(string PlayerId, int Deleted, bool LinkCleared);

public interface IGachaTransfer
{
    string SuggestedFileName(string playerId);

    // 扩展名是 .xlsx 时导出数据表格，其他导出 JSON，内容一样完整
    GachaExportOutcome Export(string playerId, string path);

    string SuggestedTemplateName(string playerId);

    // 补全用的模板，没有记录时也可以保存
    GachaExportOutcome ExportTemplate(string playerId, string path);

    // 按内容判断是数据文件、补全用的表格，还是都不是
    GachaFileCheck Check(string path);

    // 导入数据文件：JSON 或导出的数据表格
    GachaImportOutcome Import(string path);

    GachaDeleteOutcome DeletePlayer(string playerId);

    // 只删补全的记录，返回条数
    int DeleteCompleted(string playerId);
}

// 导入、导出、删除账号数据
public sealed class GachaTransfer(
    IGachaRecordStore store,
    ISettingStore settings,
    IGachaCatalogProvider catalog,
    TimeProvider time,
    string appVersion) : IGachaTransfer
{
    // 几万条记录也只有几 MB
    private const long MaxImportSize = 64 * 1024 * 1024;

    public string SuggestedFileName(string playerId) =>
        $"Xiyin-抽卡记录-{playerId}-{time.GetLocalNow():yyyyMMdd}.json";

    public string SuggestedTemplateName(string playerId) =>
        $"Xiyin-补全模板-{playerId}-{time.GetLocalNow():yyyyMMdd}.xlsx";

    public GachaExportOutcome Export(string playerId, string path)
    {
        var records = store.GetAll(playerId);
        if (records.Count == 0)
        {
            return new GachaExportOutcome(GachaExportKind.NoRecords);
        }

        var bytes = IsWorkbook(path)
            ? GachaWorkbook.WriteRecords(records, catalog.Catalog)
            : GachaExchange.Write(new GachaExchangePlayer(playerId, records), time.GetUtcNow(), appVersion);
        return Save(path, bytes, records.Count);
    }

    public GachaExportOutcome ExportTemplate(string playerId, string path) =>
        Save(path, GachaWorkbook.WriteTemplate(store.GetAll(playerId), catalog.Catalog), 0);

    private static GachaExportOutcome Save(string path, byte[] bytes, int count)
    {
        // 先写临时文件，写完再改名，避免中断后留下半个文件
        var temp = path + ".xiyin-tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite: true);
            return new GachaExportOutcome(GachaExportKind.Exported, count, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            TryDelete(temp);
            return new GachaExportOutcome(GachaExportKind.Failed, Error: e.Message);
        }
    }

    public GachaFileCheck Check(string path)
    {
        try
        {
            return new FileInfo(path).Length > MaxImportSize
                ? new GachaFileCheck(GachaFileKind.Unknown, "文件超过 64 MB")
                : GachaFileIdentifier.Identify(SharedFile.ReadAllBytes(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new GachaFileCheck(GachaFileKind.Unreadable, e.Message);
        }
    }

    public GachaImportOutcome Import(string path)
    {
        byte[] bytes;
        try
        {
            bytes = SharedFile.ReadAllBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new GachaImportOutcome(GachaImportKind.Unreadable, [], Error: e.Message);
        }

        var parsed = GachaFileIdentifier.IsWorkbook(bytes) ? GachaDataSheet.Parse(bytes) : GachaExchange.Parse(Encoding.UTF8.GetString(bytes));
        if (!parsed.Succeeded)
        {
            return new GachaImportOutcome(GachaImportKind.Invalid, [], Parse: parsed);
        }

        try
        {
            var records = new List<GachaRecord>();
            var skipped = 0;
            var reconciler = new GachaReconciler(catalog.Catalog);
            foreach (var player in parsed.Players)
            {
                skipped += Combine(player, reconciler, records);
            }

            var added = store.Merge(records, reconciler.Adjustment);
            return new GachaImportOutcome(
                GachaImportKind.Imported, parsed.Players, added, Adjustment: reconciler.Adjustment, SkippedCompleted: skipped);
        }
        catch (SqliteException e)
        {
            return new GachaImportOutcome(GachaImportKind.Failed, [], Error: e.Message);
        }
    }

    // 同一个卡池本机和文件里都有补全的记录时，用本机的。返回没有导入的补全记录条数
    private int Combine(GachaExchangePlayer player, GachaReconciler reconciler, List<GachaRecord> records)
    {
        var local = store.GetAll(player.PlayerId);
        var localIds = local.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        var completedPools = local.Where(r => r.Source != GachaRecordSource.Official).Select(r => r.PoolType).ToHashSet();

        // 补全的记录在文件里：以文件为准，用本机的官方记录调整
        var fromFile = player.Records.Where(r => !completedPools.Contains(r.PoolType)).ToList();
        reconciler.Reconcile(fromFile, local.Where(r => !completedPools.Contains(r.PoolType)).ToList(), complete: false);

        // 补全的记录在本机：用文件里的官方记录调整
        var official = player.Records
            .Where(r => completedPools.Contains(r.PoolType) && r.Source == GachaRecordSource.Official)
            .ToList();
        reconciler.Reconcile(local, official, complete: false);

        var removed = reconciler.Adjustment.Removed.Select(r => (r.PlayerId, r.Id)).ToHashSet();
        records.AddRange(fromFile.Where(r => !removed.Contains((r.PlayerId, r.Id))));
        records.AddRange(official);
        return player.Records.Count(r =>
            completedPools.Contains(r.PoolType) && r.Source != GachaRecordSource.Official && !localIds.Contains(r.Id));
    }

    public GachaDeleteOutcome DeletePlayer(string playerId)
    {
        var deleted = store.DeletePlayer(playerId);
        new GachaUpdateTimes(settings).Remove(playerId);

        var link = settings.Get(SettingKeys.GachaLastLink) is { } url ? GachaLinkParser.Parse(url) : null;
        var clear = link?.PlayerId == playerId;
        if (clear)
        {
            settings.Set(SettingKeys.GachaLastLink, "");
        }

        return new GachaDeleteOutcome(playerId, deleted, clear);
    }

    public int DeleteCompleted(string playerId) => store.DeleteCompleted(playerId);

    private static bool IsWorkbook(string path) =>
        string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase);

    public static string EntryVersion()
    {
        var version = Assembly.GetEntryAssembly()?
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion ?? "0.0.0";
        var plus = version.IndexOf('+');
        return plus < 0 ? version : version[..plus];
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}