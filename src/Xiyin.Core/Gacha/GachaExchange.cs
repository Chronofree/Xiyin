using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Xiyin.Core.Common;

namespace Xiyin.Core.Gacha;

public sealed record GachaExchangePlayer(string PlayerId, IReadOnlyList<GachaRecord> Records);

public enum GachaExchangeError
{
    None,

    InvalidJson,

    NoWuwaSection,

    InvalidPlayer,

    InvalidRecord,

    IdMismatch,

    // 数据表格，原因在 Detail 里
    InvalidSheet,
}

public sealed record GachaExchangeParseResult(
    IReadOnlyList<GachaExchangePlayer> Players,
    GachaExchangeError Error = GachaExchangeError.None,
    int? PlayerIndex = null,
    int? RecordIndex = null,
    string? Detail = null)
{
    public bool Succeeded => Error == GachaExchangeError.None;

    public static GachaExchangeParseResult Fail(
        GachaExchangeError error, int? playerIndex = null, int? recordIndex = null, string? detail = null) =>
        new([], error, playerIndex, recordIndex, detail);
}

public static class GachaExchange
{
    public const string FormatVersion = "v1.0";
    public const string GameKey = "wuwa";
    public const string AppName = "Xiyin";

    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly string[] RequiredFields = ["id", "gacha_type", "time", "item_id", "name", "item_type", "rank_type"];

    public static byte[] Write(GachaExchangePlayer player, DateTimeOffset now, string appVersion, string appName = AppName)
    {
        var options = new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, options))
        {
            writer.WriteStartObject();

            writer.WriteStartObject("info");
            writer.WriteNumber("export_timestamp", now.ToUnixTimeSeconds());
            writer.WriteString("export_app", appName);
            writer.WriteString("export_app_version", appVersion);
            writer.WriteString("version", FormatVersion);
            writer.WriteEndObject();

            writer.WriteStartArray(GameKey);
            writer.WriteStartObject();
            writer.WriteString("uid", player.PlayerId);
            writer.WriteNumber("timezone", (int)GachaRecordIds.ServerOffset.TotalHours);
            writer.WriteString("lang", "zh-Hans");
            writer.WriteStartArray("list");

            foreach (var record in player.Records.OrderBy(r => r.Time).ThenBy(r => r.Id, StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("id", record.Id);
                writer.WriteString("gacha_type", record.PoolType.ToString(Invariant));
                writer.WriteString("time", record.Time.ToOffset(GachaRecordIds.ServerOffset).ToString(TimeFormat, Invariant));
                writer.WriteString("item_id", record.ItemId);
                writer.WriteString("name", record.Name);
                writer.WriteString("item_type", record.ItemType);
                writer.WriteString("rank_type", record.Rank.ToString(Invariant));
                writer.WriteString("count", record.Count.ToString(Invariant));
                if (SourceKey(record.Source) is { } source)
                {
                    writer.WriteString("source", source);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteEndArray();

            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    public static GachaExchangeParseResult Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json.TrimStart((char)0xFEFF));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty(GameKey, out var game)
                || game.ValueKind != JsonValueKind.Array
                || game.GetArrayLength() == 0)
            {
                return GachaExchangeParseResult.Fail(GachaExchangeError.NoWuwaSection);
            }

            var players = new List<GachaExchangePlayer>();
            var playerIndex = 0;
            foreach (var entry in game.EnumerateArray())
            {
                playerIndex++;
                if (entry.ValueKind != JsonValueKind.Object
                    || entry.ReadStringOrNumber("uid") is not { } uid
                    || !entry.TryGetProperty("list", out var list)
                    || list.ValueKind != JsonValueKind.Array)
                {
                    return GachaExchangeParseResult.Fail(GachaExchangeError.InvalidPlayer, playerIndex, detail: "缺少 uid 或 list");
                }

                var offset = GachaRecordIds.ServerOffset;
                if (entry.TryGetProperty("timezone", out _))
                {
                    if (entry.ReadInt("timezone", NumberStyles.AllowLeadingSign) is not { } zone || zone is < -12 or > 14)
                    {
                        return GachaExchangeParseResult.Fail(GachaExchangeError.InvalidPlayer, playerIndex, detail: "timezone 不是 -12 到 14 的整数");
                    }

                    offset = TimeSpan.FromHours(zone);
                }

                var records = new List<GachaRecord>(list.GetArrayLength());
                var recordIndex = 0;
                foreach (var item in list.EnumerateArray())
                {
                    recordIndex++;
                    var (record, reason) = ParseRecord(uid, item, offset);
                    if (record is null)
                    {
                        return GachaExchangeParseResult.Fail(GachaExchangeError.InvalidRecord, playerIndex, recordIndex, reason);
                    }

                    if (!GachaRecordIds.Matches(record))
                    {
                        return GachaExchangeParseResult.Fail(GachaExchangeError.IdMismatch, playerIndex, recordIndex,
                            $"id {record.Id} 与时间和卡池类型对不上");
                    }

                    records.Add(record);
                }

                players.Add(new GachaExchangePlayer(uid, records));
            }

            return new GachaExchangeParseResult(players);
        }
        catch (JsonException)
        {
            return GachaExchangeParseResult.Fail(GachaExchangeError.InvalidJson);
        }
    }

    private static (GachaRecord? Record, string Reason) ParseRecord(string uid, JsonElement item, TimeSpan offset)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return (null, "不是一个对象");
        }

        foreach (var field in RequiredFields)
        {
            if (item.ReadStringOrNumber(field) is null)
            {
                return (null, $"缺少 {field}");
            }
        }

        if (!int.TryParse(item.ReadStringOrNumber("gacha_type"), NumberStyles.None, Invariant, out var poolType) || poolType is < 1 or > 99)
        {
            return (null, "gacha_type 不是 1 到 99 的整数");
        }

        if (!DateTime.TryParseExact(item.ReadStringOrNumber("time"), TimeFormat, Invariant, DateTimeStyles.None, out var time))
        {
            return (null, "time 的格式应为 yyyy-MM-dd HH:mm:ss");
        }

        if (!int.TryParse(item.ReadStringOrNumber("rank_type"), NumberStyles.None, Invariant, out var rank) || rank is < 1 or > 5)
        {
            return (null, "rank_type 不是 1 到 5 的整数");
        }

        var count = 1;
        if (item.ReadStringOrNumber("count") is { } countText
            && (!int.TryParse(countText, NumberStyles.None, Invariant, out count) || count < 1))
        {
            return (null, "count 不是正整数");
        }

        var source = GachaRecordSource.Official;
        if (item.TryGetProperty("source", out _))
        {
            switch (item.ReadStringOrNumber("source"))
            {
                case "manual":
                    source = GachaRecordSource.Manual;
                    break;
                case "simulated":
                    source = GachaRecordSource.Simulated;
                    break;
                default:
                    return (null, "source 应为 manual 或 simulated");
            }
        }

        var record = new GachaRecord(
            uid,
            item.ReadStringOrNumber("id")!,
            poolType,
            new DateTimeOffset(time, offset).ToOffset(GachaRecordIds.ServerOffset),
            item.ReadStringOrNumber("item_id")!,
            item.ReadStringOrNumber("name")!,
            item.ReadStringOrNumber("item_type")!,
            rank,
            count,
            source);
        return (record, "");
    }

    // 官方记录不写来源，和以前的文件一样
    private static string? SourceKey(GachaRecordSource source) => source switch
    {
        GachaRecordSource.Manual => "manual",
        GachaRecordSource.Simulated => "simulated",
        _ => null,
    };
}