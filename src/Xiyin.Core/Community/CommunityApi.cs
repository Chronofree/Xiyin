using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Xiyin.Core.Community;

public enum CommunityApiStatus
{
    Success,

    LoginExpired,

    ServerError,

    HttpError,

    Timeout,

    NetworkError,

    InvalidResponse,
}

public sealed record CommunityResult<T>(CommunityApiStatus Status, T? Value, int? Code = null, string? Message = null)
{
    public bool IsSuccess => Status == CommunityApiStatus.Success;

    public static CommunityResult<T> Ok(T value, int? code = null, string? message = null) =>
        new(CommunityApiStatus.Success, value, code, message);

    public static CommunityResult<T> Fail(CommunityApiStatus status, int? code = null, string? message = null) =>
        new(status, default, code, message);
}

public sealed record AccessToken(string Value)
{
    public override string ToString() => "AccessToken(***)";
}

public interface ICommunityApi
{
    Task<CommunityResult<IReadOnlyList<CommunityRole>>> GetRolesAsync(CommunityCredential credential, CancellationToken cancellationToken = default);

    Task<CommunityResult<AccessToken>> RequestAccessTokenAsync(CommunityCredential credential, CommunityRole role, CancellationToken cancellationToken = default);

    Task<CommunityResult<bool>> SendSmsCodeAsync(string mobile, string captchaResult, CancellationToken cancellationToken = default);

    Task<CommunityResult<CommunityCredential>> LoginAsync(string mobile, string smsCode, string deviceId, CancellationToken cancellationToken = default);

    Task<CommunityResult<SignStatus>> GetSignStatusAsync(CommunityCredential credential, CommunityRole role, CancellationToken cancellationToken = default);

    Task<CommunityResult<IReadOnlyList<SignRecord>>> GetSignRecordsAsync(CommunityCredential credential, CommunityRole role, CancellationToken cancellationToken = default);

    Task<CommunityResult<SignInOutcome>> SignInAsync(CommunityCredential credential, CommunityRole role, int month, CancellationToken cancellationToken = default);

    Task<CommunityResult<bool>> RefreshGameDataAsync(CommunityCredential credential, CommunityRole role, AccessToken token, CancellationToken cancellationToken = default);

    Task<CommunityResult<string>> GetDailyDataAsync(CommunityCredential credential, CommunityRole role, AccessToken token, CancellationToken cancellationToken = default);

    Task<CommunityResult<string>> GetBaseDataAsync(CommunityCredential credential, CommunityRole role, AccessToken token, CancellationToken cancellationToken = default);

    // 返回 data 原文 JSON
    Task<CommunityResult<string>> GetTowerDataAsync(CommunityCredential credential, CommunityRole role, AccessToken token, TowerKind kind, CancellationToken cancellationToken = default);

    // 资源简报：可查的期数，返回 data 原文 JSON
    Task<CommunityResult<string>> GetBriefingPeriodsAsync(CommunityCredential credential, CancellationToken cancellationToken = default);

    // 资源简报：一期的明细，返回 data 原文 JSON
    Task<CommunityResult<string>> GetBriefingAsync(CommunityCredential credential, CommunityRole role, AccessToken token, BriefingKind kind, int period, CancellationToken cancellationToken = default);
}

public sealed class CommunityApi(HttpClient http) : ICommunityApi
{
    public const string BaseUrl = "https://api.kurobbs.com";
    public const string GameId = "3";
    public const string ServerId = "76402e5b20be2c39f095a152090afddc";
    public const string Source = "android";
    public const string UserAgent = "Mozilla/5.0 (Linux; Android 9; 23116PN5BC Build/PQ3A.190605.02201427; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/124.0.6367.82 Mobile Safari/537.36 Kuro/2.5.0 KuroGameBox/2.5.0";

    public const string H5Version = "3.1.3";
    public const string H5UserAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_6 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) KuroGameBox/3.1.3";

    private const string FormType = "application/x-www-form-urlencoded";
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);
    private static readonly Regex MobilePattern = new(@"^1[3-9]\d{9}$");

    public static string SmsUrl => $"{BaseUrl}/user/getSmsCodeForH5";

    public static string RolesUrl => $"{BaseUrl}/gamer/role/list?gameId={GameId}";

    public static string AccessTokenUrl(CommunityRole role) =>
        $"{BaseUrl}/aki/roleBox/requestToken?serverId={ServerId}&roleId={Uri.EscapeDataString(role.RoleId)}&userId={Uri.EscapeDataString(role.UserId)}";

    public static string LoginUrl(string mobile, string smsCode, string deviceId) =>
        $"{BaseUrl}/user/sdkLogin?code={Uri.EscapeDataString(smsCode)}&mobile={Uri.EscapeDataString(mobile)}&devCode={Uri.EscapeDataString(deviceId)}";

    public static string SignStatusUrl(CommunityRole role) => $"{BaseUrl}/encourage/signIn/initSignInV2?{SignQuery(role)}";

    public static string SignRecordsUrl(CommunityRole role) => $"{BaseUrl}/encourage/signIn/queryRecordV2?{SignQuery(role)}";

    public static string SignInUrl(CommunityRole role, int month) => $"{BaseUrl}/encourage/signIn/v2?{SignQuery(role)}&reqMonth={month:00}";

    public static string WidgetRefreshUrl => $"{BaseUrl}/gamer/widget/game3/refresh?type=1&sizeType=2";

    public static string RoleRefreshUrl => $"{BaseUrl}/aki/roleBox/akiBox/refreshData";

    public static string BaseDataUrl => $"{BaseUrl}/aki/roleBox/akiBox/baseData";

    public static string DailyDataUrl(CommunityRole role) =>
        $"{BaseUrl}/gamer/widget/game3/getData?type=2&roleId={Uri.EscapeDataString(role.RoleId)}&sizeType=1&gameId={GameId}&serverId={ServerId}";

    public static string AdversityUrl => $"{BaseUrl}/aki/roleBox/akiBox/towerDataDetail";

    public static string MatrixUrl => $"{BaseUrl}/aki/roleBox/akiBox/newTowerDetail";

    public static string BriefingPeriodsUrl => $"{BaseUrl}/aki/resource/period/list";

    public static string BriefingUrl(BriefingKind kind) => $"{BaseUrl}/aki/resource/{BriefingKinds.Key(kind)}";

    public static string SlashUrl(CommunityRole role) =>
        $"{BaseUrl}/aki/roleBox/akiBox/slashDetail?gameId={GameId}&serverId={ServerId}&roleId={Uri.EscapeDataString(role.RoleId)}";

    public static bool IsValidMobile(string mobile) => MobilePattern.IsMatch(mobile);

    public static string NewDeviceId() => Guid.NewGuid().ToString("N");

    public async Task<CommunityResult<IReadOnlyList<CommunityRole>>> GetRolesAsync(
        CommunityCredential credential, CancellationToken cancellationToken = default)
    {
        var headers = new Dictionary<string, string> { ["source"] = Source, ["token"] = credential.Token };
        var sent = await SendAsync(RolesUrl, headers, cancellationToken);
        return sent.Text is { } text
            ? CommunityParser.ParseRoles(text)
            : CommunityResult<IReadOnlyList<CommunityRole>>.Fail(sent.Status, sent.HttpCode, sent.Message);
    }

    public async Task<CommunityResult<AccessToken>> RequestAccessTokenAsync(
        CommunityCredential credential, CommunityRole role, CancellationToken cancellationToken = default)
    {
        var headers = new Dictionary<string, string> { ["source"] = Source, ["B-At"] = "", ["token"] = credential.Token };
        var sent = await SendAsync(AccessTokenUrl(role), headers, cancellationToken);
        return sent.Text is { } text
            ? CommunityParser.ParseAccessToken(text)
            : CommunityResult<AccessToken>.Fail(sent.Status, sent.HttpCode, sent.Message);
    }

    public async Task<CommunityResult<bool>> SendSmsCodeAsync(
        string mobile, string captchaResult, CancellationToken cancellationToken = default)
    {
        var headers = new Dictionary<string, string> { ["source"] = "h5", ["devcode"] = NewDeviceId(), ["version"] = H5Version };
        var body = Encoding.UTF8.GetBytes($"mobile={Uri.EscapeDataString(mobile)}&geeTestData={Uri.EscapeDataString(captchaResult)}");
        var sent = await SendAsync(SmsUrl, headers, cancellationToken, body, "UTF-8", H5UserAgent);
        return sent.Text is { } text
            ? CommunityParser.ParseSmsResult(text)
            : CommunityResult<bool>.Fail(sent.Status, sent.HttpCode, sent.Message);
    }

    public async Task<CommunityResult<CommunityCredential>> LoginAsync(
        string mobile, string smsCode, string deviceId, CancellationToken cancellationToken = default)
    {
        var headers = new Dictionary<string, string> { ["source"] = Source, ["devcode"] = deviceId, ["did"] = deviceId };
        var sent = await SendAsync(LoginUrl(mobile, smsCode, deviceId), headers, cancellationToken);
        return sent.Text is { } text
            ? CommunityParser.ParseLogin(text, deviceId)
            : CommunityResult<CommunityCredential>.Fail(sent.Status, sent.HttpCode, sent.Message);
    }

    public async Task<CommunityResult<SignStatus>> GetSignStatusAsync(
        CommunityCredential credential, CommunityRole role, CancellationToken cancellationToken = default)
    {
        var sent = await SendAsync(SignStatusUrl(role), SignHeaders(credential), cancellationToken);
        return sent.Text is { } text
            ? CommunityParser.ParseSignStatus(text)
            : CommunityResult<SignStatus>.Fail(sent.Status, sent.HttpCode, sent.Message);
    }

    public async Task<CommunityResult<IReadOnlyList<SignRecord>>> GetSignRecordsAsync(
        CommunityCredential credential, CommunityRole role, CancellationToken cancellationToken = default)
    {
        var sent = await SendAsync(SignRecordsUrl(role), SignHeaders(credential), cancellationToken);
        return sent.Text is { } text
            ? CommunityParser.ParseSignRecords(text)
            : CommunityResult<IReadOnlyList<SignRecord>>.Fail(sent.Status, sent.HttpCode, sent.Message);
    }

    public async Task<CommunityResult<SignInOutcome>> SignInAsync(
        CommunityCredential credential, CommunityRole role, int month, CancellationToken cancellationToken = default)
    {
        var sent = await SendAsync(SignInUrl(role, month), SignHeaders(credential), cancellationToken);
        return sent.Text is { } text
            ? CommunityParser.ParseSignIn(text)
            : CommunityResult<SignInOutcome>.Fail(sent.Status, sent.HttpCode, sent.Message);
    }

    public async Task<CommunityResult<bool>> RefreshGameDataAsync(
        CommunityCredential credential, CommunityRole role, AccessToken token, CancellationToken cancellationToken = default)
    {
        var widgetHeaders = new Dictionary<string, string> { ["source"] = Source, ["token"] = credential.Token };
        var widget = await SendAsync(WidgetRefreshUrl, widgetHeaders, cancellationToken);
        if (widget.Text is not { } widgetText)
        {
            return CommunityResult<bool>.Fail(widget.Status, widget.HttpCode, widget.Message);
        }

        var widgetResult = CommunityParser.ParseAck(widgetText);
        if (!widgetResult.IsSuccess)
        {
            return widgetResult;
        }

        var (body, type) = Multipart(role, includeGameId: true);
        var sent = await SendAsync(RoleRefreshUrl, DataHeaders(credential, token, withToken: false), cancellationToken, body, contentType: type);
        return sent.Text is { } text
            ? CommunityParser.ParseAck(text)
            : CommunityResult<bool>.Fail(sent.Status, sent.HttpCode, sent.Message);
    }

    public async Task<CommunityResult<string>> GetDailyDataAsync(
        CommunityCredential credential, CommunityRole role, AccessToken token, CancellationToken cancellationToken = default)
    {
        var sent = await SendAsync(DailyDataUrl(role), DataHeaders(credential, token, withToken: true), cancellationToken);
        return sent.Text is { } text
            ? CommunityParser.ParseDataJson(text)
            : CommunityResult<string>.Fail(sent.Status, sent.HttpCode, sent.Message);
    }

    public async Task<CommunityResult<string>> GetBaseDataAsync(
        CommunityCredential credential, CommunityRole role, AccessToken token, CancellationToken cancellationToken = default)
    {
        var (body, type) = Multipart(role, includeGameId: true);
        var sent = await SendAsync(BaseDataUrl, DataHeaders(credential, token, withToken: false), cancellationToken, body, contentType: type);
        return sent.Text is { } text
            ? CommunityParser.ParseDataJson(text)
            : CommunityResult<string>.Fail(sent.Status, sent.HttpCode, sent.Message);
    }

    public async Task<CommunityResult<string>> GetTowerDataAsync(
        CommunityCredential credential, CommunityRole role, AccessToken token, TowerKind kind, CancellationToken cancellationToken = default)
    {
        var headers = DataHeaders(credential, token, withToken: false);

        // 冥歌海墟的参数在地址里，另外两种用表单
        var sent = kind == TowerKind.Slash
            ? await SendAsync(SlashUrl(role), headers, cancellationToken)
            : await SendFormAsync(kind == TowerKind.Adversity ? AdversityUrl : MatrixUrl, role, kind == TowerKind.Adversity, headers, cancellationToken);
        return sent.Text is { } text
            ? CommunityParser.ParseDataJson(text)
            : CommunityResult<string>.Fail(sent.Status, sent.HttpCode, sent.Message);
    }

    public async Task<CommunityResult<string>> GetBriefingPeriodsAsync(CommunityCredential credential, CancellationToken cancellationToken = default)
    {
        var headers = new Dictionary<string, string> { ["source"] = Source, ["token"] = credential.Token };
        var sent = await SendAsync(BriefingPeriodsUrl, headers, cancellationToken, method: HttpMethod.Get);
        return sent.Text is { } text
            ? CommunityParser.ParseDataJson(text)
            : CommunityResult<string>.Fail(sent.Status, sent.HttpCode, sent.Message);
    }

    public async Task<CommunityResult<string>> GetBriefingAsync(
        CommunityCredential credential, CommunityRole role, AccessToken token, BriefingKind kind, int period, CancellationToken cancellationToken = default)
    {
        var body = Encoding.UTF8.GetBytes(
            $"period={period.ToString(CultureInfo.InvariantCulture)}&roleId={Uri.EscapeDataString(role.RoleId)}&serverId={ServerId}");
        var sent = await SendAsync(BriefingUrl(kind), DataHeaders(credential, token, withToken: true), cancellationToken, body);
        return sent.Text is { } text
            ? CommunityParser.ParseDataJson(text)
            : CommunityResult<string>.Fail(sent.Status, sent.HttpCode, sent.Message);
    }

    private Task<(string? Text, CommunityApiStatus Status, int? HttpCode, string? Message)> SendFormAsync(
        string url, CommunityRole role, bool includeGameId, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken)
    {
        var (body, type) = Multipart(role, includeGameId);
        return SendAsync(url, headers, cancellationToken, body, contentType: type);
    }

    private static Dictionary<string, string> DataHeaders(CommunityCredential credential, AccessToken token, bool withToken)
    {
        var headers = new Dictionary<string, string>
        {
            ["Accept"] = "application/json, text/plain, */*",
            ["Source"] = Source,
            ["Devcode"] = credential.DeviceId,
            ["B-At"] = token.Value,
            ["Did"] = credential.DeviceId,
        };
        if (withToken)
        {
            headers["token"] = credential.Token;
        }

        return headers;
    }

    private static (byte[] Body, MediaTypeHeaderValue Type) Multipart(CommunityRole role, bool includeGameId)
    {
        var boundary = Guid.NewGuid().ToString("N");
        var fields = new List<(string Name, string Value)> { ("serverId", ServerId), ("roleId", role.RoleId) };
        if (includeGameId)
        {
            fields.Add(("gameId", GameId));
        }

        var builder = new StringBuilder();
        foreach (var (name, value) in fields)
        {
            builder.Append($"--{boundary}\r\nContent-Disposition: form-data; name=\"{name}\"\r\n\r\n{value}\r\n");
        }

        builder.Append($"--{boundary}--\r\n");
        var type = new MediaTypeHeaderValue("multipart/form-data");
        type.Parameters.Add(new NameValueHeaderValue("boundary", boundary));
        return (Encoding.UTF8.GetBytes(builder.ToString()), type);
    }

    private static string SignQuery(CommunityRole role) =>
        $"gameId={GameId}&serverId={ServerId}&roleId={Uri.EscapeDataString(role.RoleId)}&userId={Uri.EscapeDataString(role.UserId)}";

    private static Dictionary<string, string> SignHeaders(CommunityCredential credential) => new()
    {
        ["Accept"] = "application/json, text/plain, */*",
        ["pragma"] = "no-cache",
        ["cache-control"] = "no-cache",
        ["sec-ch-ua"] = "\"Chromium\";v=\"124\", \"Android WebView\";v=\"124\", \"Not-A.Brand\";v=\"99\"",
        ["sec-ch-ua-platform"] = "\"Android\"",
        ["source"] = Source,
        ["devcode"] = credential.DeviceId,
        ["origin"] = "https://web-static.kurobbs.com",
        ["x-requested-with"] = "com.kurogame.kjq",
        ["sec-fetch-site"] = "same-site",
        ["sec-fetch-mode"] = "cors",
        ["sec-fetch-dest"] = "empty",
        ["accept-language"] = "zh-CN,zh;q=0.9,en-US;q=0.8,en;q=0.7",
        ["priority"] = "u=1, i",
        ["token"] = credential.Token,
    };

    private async Task<(string? Text, CommunityApiStatus Status, int? HttpCode, string? Message)> SendAsync(
        string url,
        IReadOnlyDictionary<string, string> headers,
        CancellationToken cancellationToken,
        byte[]? body = null,
        string? charSet = null,
        string userAgent = UserAgent,
        MediaTypeHeaderValue? contentType = null,
        HttpMethod? method = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);

        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, url);
        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        if (request.Method == HttpMethod.Post)
        {
            request.Content = new ByteArrayContent(body ?? []);
            request.Content.Headers.ContentType = contentType ?? new MediaTypeHeaderValue(FormType) { CharSet = charSet };
        }

        try
        {
            using var response = await http.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                return (null, CommunityApiStatus.HttpError, (int)response.StatusCode, null);
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(timeout.Token);
            return (Encoding.UTF8.GetString(bytes), CommunityApiStatus.Success, null, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, CommunityApiStatus.Timeout, null, null);
        }
        catch (HttpRequestException e)
        {
            return (null, CommunityApiStatus.NetworkError, null, e.Message);
        }
    }
}

public static class CommunityParser
{
    private const int SuccessCode = 200;
    private const int AccessTokenAlsoSuccess = 10902;
    private const int LoginExpiredCode = 220;
    private const string ServerTimeFormat = "yyyy-MM-dd HH:mm:ss";

    public static CommunityResult<IReadOnlyList<CommunityRole>> ParseRoles(string json) =>
        Parse<IReadOnlyList<CommunityRole>>(json, [SuccessCode], data =>
        {
            if (data.ValueKind == JsonValueKind.Null)
            {
                return Array.Empty<CommunityRole>();
            }

            if (data.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var roles = new List<CommunityRole>(data.GetArrayLength());
            foreach (var item in data.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || ReadText(item, "userId") is not { } userId
                    || ReadText(item, "roleId") is not { } roleId)
                {
                    return null;
                }

                roles.Add(new CommunityRole(userId, roleId, ReadText(item, "roleName") ?? ""));
            }

            return roles;
        });

    public static CommunityResult<AccessToken> ParseAccessToken(string json) =>
        Parse<AccessToken>(json, [SuccessCode, AccessTokenAlsoSuccess], data =>
        {
            // data 可能是 JSON 字符串
            if (data.ValueKind == JsonValueKind.String)
            {
                try
                {
                    using var inner = JsonDocument.Parse(data.GetString()!);
                    return ReadAccessToken(inner.RootElement);
                }
                catch (JsonException)
                {
                    return null;
                }
            }

            return ReadAccessToken(data);
        });

    public static CommunityResult<bool> ParseSmsResult(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json.TrimStart((char)0xFEFF));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return CommunityResult<bool>.Fail(CommunityApiStatus.InvalidResponse);
            }

            int? code = root.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out var v) ? v : null;
            var message = root.TryGetProperty("msg", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
            var success = (root.TryGetProperty("success", out var s) && s.ValueKind == JsonValueKind.True) || code is 0 or SuccessCode;

            return success
                ? CommunityResult<bool>.Ok(true, code, message)
                : CommunityResult<bool>.Fail(code is null ? CommunityApiStatus.InvalidResponse : CommunityApiStatus.ServerError, code, message);
        }
        catch (JsonException)
        {
            return CommunityResult<bool>.Fail(CommunityApiStatus.InvalidResponse);
        }
    }

    public static CommunityResult<CommunityCredential> ParseLogin(string json, string deviceId)
    {
        var result = Parse<CommunityCredential>(json, [SuccessCode], data =>
            data.ValueKind == JsonValueKind.Object && ReadText(data, "token") is { } token
                ? new CommunityCredential(token, deviceId)
                : null);

        return result.Status == CommunityApiStatus.LoginExpired
            ? CommunityResult<CommunityCredential>.Fail(CommunityApiStatus.ServerError, result.Code, result.Message)
            : result;
    }

    public static CommunityResult<SignStatus> ParseSignStatus(string json) =>
        Parse<SignStatus>(json, [SuccessCode], data =>
        {
            if (data.ValueKind != JsonValueKind.Object
                || !data.TryGetProperty("isSigIn", out var signed)
                || signed.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return null;
            }

            var rewards = new List<SignReward>();
            if (data.TryGetProperty("signInGoodsConfigs", out var goods) && goods.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in goods.EnumerateArray())
                {
                    if (ReadText(item, "goodsName") is not { } name || ReadInt(item, "serialNum") is not { } index)
                    {
                        return null;
                    }

                    rewards.Add(new SignReward(index + 1, name, ReadInt(item, "goodsNum") ?? 0, ReadText(item, "goodsUrl") ?? ""));
                }
            }

            return new SignStatus(
                signed.GetBoolean(),
                ReadInt(data, "sigInNum") ?? 0,
                ReadInt(data, "omissionNnm") ?? 0,
                rewards.OrderBy(r => r.Day).ToList());
        });

    public static CommunityResult<IReadOnlyList<SignRecord>> ParseSignRecords(string json) =>
        Parse<IReadOnlyList<SignRecord>>(json, [SuccessCode], data =>
        {
            if (data.ValueKind == JsonValueKind.Null)
            {
                return Array.Empty<SignRecord>();
            }

            if (data.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var records = new List<SignRecord>(data.GetArrayLength());
            foreach (var item in data.EnumerateArray())
            {
                if (ReadText(item, "orderCode") is not { } order
                    || ReadText(item, "goodsName") is not { } name
                    || ReadText(item, "sigInDate") is not { } dateText
                    || !DateTime.TryParseExact(dateText, ServerTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    return null;
                }

                records.Add(new SignRecord(
                    order,
                    ReadText(item, "goodsId") ?? "",
                    name,
                    ReadInt(item, "goodsNum") ?? 0,
                    ReadText(item, "goodsUrl") ?? "",
                    new DateTimeOffset(date, SignSchedule.ServerOffset),
                    ReadInt(item, "type") ?? 0));
            }

            return records;
        });

    public static CommunityResult<SignInOutcome> ParseSignIn(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json.TrimStart((char)0xFEFF));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("code", out var c)
                || !c.TryGetInt32(out var code))
            {
                return CommunityResult<SignInOutcome>.Fail(CommunityApiStatus.InvalidResponse);
            }

            var message = root.TryGetProperty("msg", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
            if (code == SuccessCode)
            {
                return CommunityResult<SignInOutcome>.Ok(SignInOutcome.Signed, code, message);
            }

            if (message is not null && message.Contains("重复签到", StringComparison.Ordinal))
            {
                return CommunityResult<SignInOutcome>.Ok(SignInOutcome.AlreadySigned, code, message);
            }

            return CommunityResult<SignInOutcome>.Fail(
                IsLoginExpired(code, message) ? CommunityApiStatus.LoginExpired : CommunityApiStatus.ServerError, code, message);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return CommunityResult<SignInOutcome>.Fail(CommunityApiStatus.InvalidResponse);
        }
    }

    public static CommunityResult<bool> ParseAck(string json)
    {
        var result = Parse<string>(json, [SuccessCode], _ => "");
        return result.IsSuccess
            ? CommunityResult<bool>.Ok(true, result.Code, result.Message)
            : CommunityResult<bool>.Fail(result.Status, result.Code, result.Message);
    }

    // 返回 data 的 JSON 文本
    public static CommunityResult<string> ParseDataJson(string json) =>
        Parse<string>(json, [SuccessCode, AccessTokenAlsoSuccess], data =>
        {
            if (data.ValueKind == JsonValueKind.Object)
            {
                return data.GetRawText();
            }

            return data.ValueKind == JsonValueKind.String && data.GetString() is { } text && text.TrimStart().StartsWith('{')
                ? text
                : null;
        });

    public static bool IsLoginExpired(int code, string? message) =>
        code == LoginExpiredCode
        || (code != SuccessCode && message is not null
            && (message.Contains("登录已过期", StringComparison.Ordinal)
                || message.Contains("token", StringComparison.OrdinalIgnoreCase)));

    private static AccessToken? ReadAccessToken(JsonElement element) =>
        element.ValueKind == JsonValueKind.Object && ReadText(element, "accessToken") is { } token
            ? new AccessToken(token)
            : null;

    private static CommunityResult<T> Parse<T>(string json, int[] successCodes, Func<JsonElement, T?> readData)
        where T : class
    {
        try
        {
            using var document = JsonDocument.Parse(json.TrimStart((char)0xFEFF));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("code", out var codeElement)
                || !codeElement.TryGetInt32(out var code))
            {
                return CommunityResult<T>.Fail(CommunityApiStatus.InvalidResponse);
            }

            var message = root.TryGetProperty("msg", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;

            if (IsLoginExpired(code, message))
            {
                return CommunityResult<T>.Fail(CommunityApiStatus.LoginExpired, code, message);
            }

            if (!successCodes.Contains(code))
            {
                return CommunityResult<T>.Fail(CommunityApiStatus.ServerError, code, message);
            }

            var data = root.TryGetProperty("data", out var d) ? d : default;
            return readData(data) is { } value
                ? CommunityResult<T>.Ok(value, code, message)
                : CommunityResult<T>.Fail(CommunityApiStatus.InvalidResponse, code, message);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return CommunityResult<T>.Fail(CommunityApiStatus.InvalidResponse);
        }
    }

    private static int? ReadInt(JsonElement element, string name) =>
        ReadText(element, name) is { } text && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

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
}
