using System.Text;
using System.Text.Json;
using Xiyin.Core.Common;

namespace Xiyin.Core.Redeem;

// IsOfficial：官方发的，否则是玩家评论统计的；IsEstimated：没人写有效期，是推算的
public sealed record RedeemCodes(
    IReadOnlyList<string> Codes, DateTimeOffset ExpiresAt, bool IsOfficial, bool IsEstimated = false);

// 保存在本机的进度，不含玩家信息
public sealed record RedeemState
{
    // 失败也算一次
    public DateTimeOffset? LastCheckAt { get; init; }

    // 预告里写的开播时间
    public DateTimeOffset? StartsAt { get; init; }

    // 已经看过正文的预告，不再重复读取
    public string PreviewPostId { get; init; } = "";

    // 最近一次的回顾
    public string ReviewPostId { get; init; } = "";

    public DateTimeOffset? ReviewAt { get; init; }

    public RedeemCodes? Codes { get; init; }

    // 标记过“已兑换”的，“角色 ID:兑换码”；没有登录账号时角色 ID 为空
    public IReadOnlyList<string> Used { get; init; } = [];

    // 以前版本的，统计玩家评论时排除
    public IReadOnlyList<string> Past { get; init; } = [];
}

public static class RedeemStateFormat
{
    public static string Write(RedeemState state)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            WriteTime(writer, "lastCheck", state.LastCheckAt);
            WriteTime(writer, "startsAt", state.StartsAt);
            writer.WriteString("previewPost", state.PreviewPostId);
            writer.WriteString("reviewPost", state.ReviewPostId);
            WriteTime(writer, "reviewAt", state.ReviewAt);
            if (state.Codes is { } codes)
            {
                writer.WriteStartObject("current");
                WriteTexts(writer, "codes", codes.Codes);
                WriteTime(writer, "expiresAt", codes.ExpiresAt);
                writer.WriteBoolean("official", codes.IsOfficial);
                writer.WriteBoolean("estimated", codes.IsEstimated);
                writer.WriteEndObject();
            }

            WriteTexts(writer, "used", state.Used);
            WriteTexts(writer, "past", state.Past);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // 内容坏了当作没有
    public static RedeemState Read(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return new RedeemState();
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new RedeemState();
            }

            return new RedeemState
            {
                LastCheckAt = ReadTime(root, "lastCheck"),
                StartsAt = ReadTime(root, "startsAt"),
                PreviewPostId = root.ReadString("previewPost") ?? "",
                ReviewPostId = root.ReadString("reviewPost") ?? "",
                ReviewAt = ReadTime(root, "reviewAt"),
                Codes = root.ReadObject("current") is { } current && ReadTime(current, "expiresAt") is { } expiresAt
                    ? new RedeemCodes(
                        ReadTexts(current, "codes"), expiresAt, current.ReadBool("official") == true, current.ReadBool("estimated") == true)
                    : null,
                Used = ReadTexts(root, "used"),
                Past = ReadTexts(root, "past"),
            };
        }
        catch (Exception e) when (e is JsonException or ArgumentOutOfRangeException)
        {
            return new RedeemState();
        }
    }

    private static void WriteTime(Utf8JsonWriter writer, string name, DateTimeOffset? time)
    {
        if (time is { } value)
        {
            writer.WriteNumber(name, value.ToUnixTimeSeconds());
        }
    }

    private static void WriteTexts(Utf8JsonWriter writer, string name, IReadOnlyList<string> texts)
    {
        writer.WriteStartArray(name);
        foreach (var text in texts)
        {
            writer.WriteStringValue(text);
        }

        writer.WriteEndArray();
    }

    private static DateTimeOffset? ReadTime(JsonElement element, string name) =>
        element.ReadLong(name) is { } seconds ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

    private static List<string> ReadTexts(JsonElement element, string name) =>
        element.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList()
            : [];
}
