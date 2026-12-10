using System.Reflection;
using System.Text;
using Microsoft.Data.Sqlite;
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
    string? Error = null)
{
    public int InFile => Players.Sum(p => p.Records.Count);
}

public sealed record GachaDeleteOutcome(string PlayerId, int Deleted, bool LinkCleared);

public interface IGachaTransfer
{
    string SuggestedFileName(string playerId);

    GachaExportOutcome Export(string playerId, string path);

    GachaImportOutcome Import(string path);

    GachaDeleteOutcome DeletePlayer(string playerId);
}

// 导入、导出、删除账号数据
public sealed class GachaTransfer(
    IGachaRecordStore store,
    ISettingStore settings,
    TimeProvider time,
    string appVersion) : IGachaTransfer
{
    public string SuggestedFileName(string playerId) =>
        $"Xiyin-抽卡记录-{playerId}-{time.GetLocalNow():yyyyMMdd}.json";

    public GachaExportOutcome Export(string playerId, string path)
    {
        var records = store.GetAll(playerId);
        if (records.Count == 0)
        {
            return new GachaExportOutcome(GachaExportKind.NoRecords);
        }

        var bytes = GachaExchange.Write(new GachaExchangePlayer(playerId, records), time.GetUtcNow(), appVersion);

        // 先写临时文件，写完再改名，避免中断后留下半个文件
        var temp = path + ".xiyin-tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite: true);
            return new GachaExportOutcome(GachaExportKind.Exported, records.Count, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            TryDelete(temp);
            return new GachaExportOutcome(GachaExportKind.Failed, Error: e.Message);
        }
    }

    public GachaImportOutcome Import(string path)
    {
        string json;
        try
        {
            json = File.ReadAllText(path, Encoding.UTF8);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new GachaImportOutcome(GachaImportKind.Unreadable, [], Error: e.Message);
        }

        var parsed = GachaExchange.Parse(json);
        if (!parsed.Succeeded)
        {
            return new GachaImportOutcome(GachaImportKind.Invalid, [], Parse: parsed);
        }

        try
        {
            var added = store.Merge(parsed.Players.SelectMany(p => p.Records).ToList());
            return new GachaImportOutcome(GachaImportKind.Imported, parsed.Players, added);
        }
        catch (SqliteException e)
        {
            return new GachaImportOutcome(GachaImportKind.Failed, [], Error: e.Message);
        }
    }

    public GachaDeleteOutcome DeletePlayer(string playerId)
    {
        var deleted = store.DeletePlayer(playerId);

        var link = settings.Get(SettingKeys.GachaLastLink) is { } url ? GachaLinkParser.Parse(url) : null;
        var clear = link?.PlayerId == playerId;
        if (clear)
        {
            settings.Set(SettingKeys.GachaLastLink, "");
        }

        return new GachaDeleteOutcome(playerId, deleted, clear);
    }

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