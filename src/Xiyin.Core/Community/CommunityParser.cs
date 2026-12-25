using System.Globalization;
using System.Text.Json;
using Xiyin.Core.Common;

namespace Xiyin.Core.Community;

// 解析社区接口返回的内容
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
                    || item.ReadStringOrNumber("userId") is not { } userId
                    || item.ReadStringOrNumber("roleId") is not { } roleId)
                {
                    return null;
                }

                roles.Add(new CommunityRole(userId, roleId, item.ReadStringOrNumber("roleName") ?? ""));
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
            data.ValueKind == JsonValueKind.Object && data.ReadStringOrNumber("token") is { } token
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
                    if (item.ReadStringOrNumber("goodsName") is not { } name || item.ReadInt("serialNum", NumberStyles.Integer) is not { } index)
                    {
                        return null;
                    }

                    rewards.Add(new SignReward(index + 1, name, item.ReadInt("goodsNum", NumberStyles.Integer) ?? 0, item.ReadStringOrNumber("goodsUrl") ?? ""));
                }
            }

            return new SignStatus(
                signed.GetBoolean(),
                data.ReadInt("sigInNum", NumberStyles.Integer) ?? 0,
                data.ReadInt("omissionNnm", NumberStyles.Integer) ?? 0,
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
                if (item.ReadStringOrNumber("orderCode") is not { } order
                    || item.ReadStringOrNumber("goodsName") is not { } name
                    || item.ReadStringOrNumber("sigInDate") is not { } dateText
                    || !DateTime.TryParseExact(dateText, ServerTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    return null;
                }

                records.Add(new SignRecord(
                    order,
                    item.ReadStringOrNumber("goodsId") ?? "",
                    name,
                    item.ReadInt("goodsNum", NumberStyles.Integer) ?? 0,
                    item.ReadStringOrNumber("goodsUrl") ?? "",
                    new DateTimeOffset(date, SignSchedule.ServerOffset),
                    item.ReadInt("type", NumberStyles.Integer) ?? 0));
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
        element.ValueKind == JsonValueKind.Object && element.ReadStringOrNumber("accessToken") is { } token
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
}
