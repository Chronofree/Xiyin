using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Xiyin.Core.Gacha;

public enum GachaApiStatus
{
    Success,

    ServerError,

    HttpError,

    Timeout,

    NetworkError,

    InvalidResponse,
}

public sealed record GachaApiResult(
    GachaApiStatus Status,
    IReadOnlyList<GachaApiItem> Items,
    int? Code = null,
    string? Message = null)
{
    public static GachaApiResult Fail(GachaApiStatus status, int? code = null, string? message = null) =>
        new(status, [], code, message);
}

public interface IGachaApi
{
    Task<GachaApiResult> QueryAsync(GachaLink link, int poolType, CancellationToken cancellationToken = default);
}

// 查询一个卡池类型的全部记录（最近 6 个月）
public sealed class GachaApi(HttpClient http) : IGachaApi
{
    public const string QueryUrl = "https://gmserver-api.aki-game2.com/gacha/record/query";

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    public async Task<GachaApiResult> QueryAsync(GachaLink link, int poolType, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);

        using var content = new ByteArrayContent(BuildBody(link, poolType));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };

        try
        {
            using var response = await http.PostAsync(QueryUrl, content, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                return GachaApiResult.Fail(GachaApiStatus.HttpError, (int)response.StatusCode);
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(timeout.Token);
            return GachaApiParser.Parse(Encoding.UTF8.GetString(bytes));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return GachaApiResult.Fail(GachaApiStatus.Timeout);
        }
        catch (HttpRequestException e)
        {
            return GachaApiResult.Fail(GachaApiStatus.NetworkError, message: e.Message);
        }
    }

    public static byte[] BuildBody(GachaLink link, int poolType)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("playerId", link.PlayerId);
            writer.WriteString("recordId", link.RecordId);
            writer.WriteString("cardPoolId", link.ResourcesId);
            writer.WriteNumber("cardPoolType", poolType);
            writer.WriteString("serverId", link.ServerId);
            writer.WriteString("languageCode", link.Language);
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }
}

public static class GachaApiParser
{
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

    // code 为 0 才算成功；任何一条记录格式不对都算无效
    public static GachaApiResult Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json.TrimStart('\uFEFF'));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("code", out var codeElement)
                || codeElement.ValueKind != JsonValueKind.Number
                || !codeElement.TryGetInt32(out var code))
            {
                return GachaApiResult.Fail(GachaApiStatus.InvalidResponse);
            }

            var message = root.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String
                ? m.GetString()
                : null;

            if (code != 0)
            {
                return GachaApiResult.Fail(GachaApiStatus.ServerError, code, message);
            }

            if (!root.TryGetProperty("data", out var data) || data.ValueKind == JsonValueKind.Null)
            {
                return new GachaApiResult(GachaApiStatus.Success, [], code, message);
            }

            if (data.ValueKind != JsonValueKind.Array)
            {
                return GachaApiResult.Fail(GachaApiStatus.InvalidResponse, code, message);
            }

            var items = new List<GachaApiItem>(data.GetArrayLength());
            foreach (var element in data.EnumerateArray())
            {
                if (ParseItem(element) is not { } item)
                {
                    return GachaApiResult.Fail(GachaApiStatus.InvalidResponse, code, message);
                }

                items.Add(item);
            }

            return new GachaApiResult(GachaApiStatus.Success, items, code, message);
        }
        catch (JsonException)
        {
            return GachaApiResult.Fail(GachaApiStatus.InvalidResponse);
        }
    }

    private static GachaApiItem? ParseItem(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object
            || ReadText(element, "resourceId") is not { } itemId
            || ReadText(element, "name") is not { } name
            || ReadText(element, "resourceType") is not { } itemType
            || ReadInt(element, "qualityLevel") is not { } rank
            || ReadInt(element, "count") is not { } count
            || ReadText(element, "time") is not { } timeText
            || !DateTime.TryParseExact(timeText, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return null;
        }

        return new GachaApiItem(itemId, name, itemType, rank, count, new DateTimeOffset(time, GachaRecordIds.ServerOffset));
    }

    private static string? ReadText(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        var text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };

        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static int? ReadInt(JsonElement element, string name) =>
        ReadText(element, name) is { } text && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
}