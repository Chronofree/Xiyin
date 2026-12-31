using System.Globalization;
using System.Text;
using System.Text.Json;
using Xiyin.Core.Common;

namespace Xiyin.Core.Activity;

// Group：卡池的种类（角色活动唤取、武器活动唤取），活动为空
public sealed record ActivityPeriod(string Name, DateTimeOffset StartAt, DateTimeOffset EndAt, string Group = "");

public sealed record ActivityData(
    IReadOnlyList<ActivityPeriod> Events, IReadOnlyList<ActivityPeriod> Banners, DateTimeOffset UpdatedAt);

public static class ActivityParser
{
    private const string EventModule = "hot-content-side";
    private const string BannerModule = "events-side";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly TimeSpan ServerOffset = TimeSpan.FromHours(8);
    private static readonly string[] TimeFormats = ["yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss"];

    // 社区图鉴首页的返回；格式不对返回 null，没有时间的跳过
    public static ActivityData? Parse(string json, DateTimeOffset now)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || root.ReadInt("code") != 200
                || root.ReadObject("data") is not { } data
                || data.ReadObject("contentJson") is not { } content)
            {
                return null;
            }

            var modules = content.ReadObjects("sideModules");
            var events = modules.Where(m => m.ReadString("type") == EventModule).ToList();
            var banners = modules.Where(m => m.ReadString("type") == BannerModule).ToList();
            if (events.Count + banners.Count == 0)
            {
                return null;
            }

            return new ActivityData(
                events.SelectMany(m => m.ReadObjects("content")).Select(i => Period(i, "title", "")).OfType<ActivityPeriod>().ToList(),
                banners.SelectMany(m => (m.ReadObject("content")?.ReadObjects("tabs") ?? [])
                    .Select(i => Period(i, "name", m.ReadString("title") ?? ""))).OfType<ActivityPeriod>().ToList(),
                now);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    public static string Write(ActivityData data)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("updatedAt", data.UpdatedAt.ToUnixTimeSeconds());
            WriteList(writer, "events", data.Events);
            WriteList(writer, "banners", data.Banners);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // 读取 Write 存的内容，坏了返回 null
    public static ActivityData? Read(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object && root.ReadLong("updatedAt") is { } updated
                ? new ActivityData(ReadList(root, "events"), ReadList(root, "banners"), FromUnix(updated))
                : null;
        }
        catch (Exception e) when (e is JsonException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static ActivityPeriod? Period(JsonElement item, string nameKey, string group)
    {
        if (item.ReadString(nameKey)?.Trim() is not { Length: > 0 } name
            || item.ReadObject("countDown") is not { } countDown
            || !countDown.TryGetProperty("dateRange", out var range)
            || range.ValueKind != JsonValueKind.Array
            || range.GetArrayLength() != 2
            || Time(range[0]) is not { } start
            || Time(range[1]) is not { } end
            || end <= start)
        {
            return null;
        }

        return new ActivityPeriod(name, start, end, group);
    }

    // 时间没写时区，是北京时间
    private static DateTimeOffset? Time(JsonElement element) =>
        element.ValueKind == JsonValueKind.String
        && DateTime.TryParseExact(element.GetString(), TimeFormats, Invariant, DateTimeStyles.None, out var time)
            ? new DateTimeOffset(time, ServerOffset)
            : null;

    private static void WriteList(Utf8JsonWriter writer, string name, IReadOnlyList<ActivityPeriod> list)
    {
        writer.WriteStartArray(name);
        foreach (var period in list)
        {
            writer.WriteStartObject();
            writer.WriteString("name", period.Name);
            writer.WriteString("group", period.Group);
            writer.WriteNumber("start", period.StartAt.ToUnixTimeSeconds());
            writer.WriteNumber("end", period.EndAt.ToUnixTimeSeconds());
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static List<ActivityPeriod> ReadList(JsonElement root, string name)
    {
        var list = new List<ActivityPeriod>();
        foreach (var item in root.ReadObjects(name))
        {
            if (item.ReadNonEmpty("name") is { } title && item.ReadLong("start") is { } start && item.ReadLong("end") is { } end)
            {
                list.Add(new ActivityPeriod(title, FromUnix(start), FromUnix(end), item.ReadString("group") ?? ""));
            }
        }

        return list;
    }

    private static DateTimeOffset FromUnix(long seconds) => DateTimeOffset.FromUnixTimeSeconds(seconds).ToOffset(ServerOffset);
}
