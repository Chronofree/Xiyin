using System.Text.RegularExpressions;

namespace Xiyin.Core.Gacha;

// 抽卡记录页链接里的参数
public sealed record GachaLink(
    string Url,
    string PlayerId,
    string RecordId,
    string ResourcesId,
    string ServerId,
    string Language,
    string? GachaId,
    string? GachaType,
    string? ServerArea);

public static partial class GachaLinkParser
{
    private static readonly char[] TrailingJunk = [',', ';', ')', ']', '}', '\\'];

    // 取文本里最后一个完整的链接
    public static GachaLink? FindLast(string text)
    {
        var matches = LinkPattern().Matches(text);
        for (var i = matches.Count - 1; i >= 0; i--)
        {
            if (Parse(matches[i].Value) is { } link)
            {
                return link;
            }
        }

        return null;
    }

    // 缺少必需参数时返回 null
    public static GachaLink? Parse(string url)
    {
        var clean = Unescape(url).TrimEnd(TrailingJunk);
        var start = clean.IndexOf('?');
        if (start < 0)
        {
            return null;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in clean[(start + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=');
            if (equals > 0)
            {
                values[pair[..equals]] = Uri.UnescapeDataString(pair[(equals + 1)..]);
            }
        }

        string? Get(string key) => values.TryGetValue(key, out var value) && value.Length > 0 ? value : null;

        if (Get("player_id") is not { } player
            || Get("record_id") is not { } record
            || Get("resources_id") is not { } resources
            || Get("svr_id") is not { } server
            || Get("lang") is not { } language)
        {
            return null;
        }

        return new GachaLink(
            clean, player, record, resources, server, language,
            Get("gacha_id"), Get("gacha_type"), Get("svr_area"));
    }

    private static string Unescape(string text) =>
        EscapePattern().Replace(text, m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString());

    // 国服域名
    [GeneratedRegex(@"https://aki-gm-resources\.aki-game\.com/aki/gacha/index\.html#/record[^""'\s]*")]
    private static partial Regex LinkPattern();

    [GeneratedRegex(@"\\u([0-9A-Fa-f]{4})")]
    private static partial Regex EscapePattern();
}