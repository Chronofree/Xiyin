using System.Globalization;
using System.Text.Json;

namespace Xiyin.Core.Common;

// 从 JSON 对象里按名字取值；没有这一项或类型不对时返回 null。
// 几种读法的宽松程度不同，按数据来源选
public static class JsonRead
{
    // 只认字符串，空字符串照样返回
    public static string? ReadString(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // 只认字符串，空字符串当作没有
    public static string? ReadNonEmpty(this JsonElement element, string name) =>
        element.ReadString(name) is { Length: > 0 } text ? text : null;

    // 数字也当作文字返回，空字符串当作没有
    public static string? ReadStringOrNumber(this JsonElement element, string name)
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

    // 只认数字
    public static int? ReadInt(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : null;

    // 数字和写成文字的数字都认；styles 决定文字里能不能有正负号和空格
    public static int? ReadInt(this JsonElement element, string name, NumberStyles styles) =>
        element.ReadStringOrNumber(name) is { } text && int.TryParse(text, styles, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    // 只认数字
    public static long? ReadLong(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)
            ? number
            : null;

    // 数字和写成文字的数字都认
    public static long? ReadLongOrText(this JsonElement element, string name) =>
        element.ReadLong(name)
        ?? (long.TryParse(element.ReadString(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : (long?)null);

    public static double? ReadDouble(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;

    public static bool? ReadBool(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;

    public static JsonElement? ReadObject(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

    // 数组里的对象；其他类型的项跳过，没有时返回空列表
    public static IReadOnlyList<JsonElement> ReadObjects(this JsonElement element, string name) =>
        element.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).ToList()
            : [];
}
