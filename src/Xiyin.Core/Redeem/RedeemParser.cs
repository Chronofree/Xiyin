using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xiyin.Core.Common;

namespace Xiyin.Core.Redeem;

// At：发布时间，搜索结果里没有
public sealed record RedeemPost(string Id, string Title, DateTimeOffset? At);

public sealed record RedeemComment(string UserId, string Text)
{
    public bool IsOfficial => UserId == RedeemParser.OfficialUserId;
}

public sealed record RedeemCommentPage(IReadOnlyList<RedeemComment> Comments, bool HasNext);

// 读取社区返回的内容；格式不对返回 null
public static partial class RedeemParser
{
    public const string OfficialUserId = "10012001";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    // 搜索结果里官方发的
    public static IReadOnlyList<RedeemPost>? ReadSearch(string json) =>
        Read(json, data => data.ReadObjects("postList")
            .Where(p => p.ReadStringOrNumber("userId") == OfficialUserId)
            .Select(ReadPost)
            .OfType<RedeemPost>()
            .ToList());

    // 官方列表
    public static IReadOnlyList<RedeemPost>? ReadList(string json) =>
        Read(json, data => data.ReadObjects("list").Select(ReadPost).OfType<RedeemPost>().ToList());

    public static string? ReadPostText(string json) =>
        Read(json, data => data.ReadObject("postDetail") is { } detail ? JoinText(detail, "postContent") : null);

    public static RedeemCommentPage? ReadComments(string json) =>
        Read(json, data => new RedeemCommentPage(
            new[] { "postCommentList", "stickComments", "hotComments" }
                .SelectMany(name => data.ReadObjects(name))
                .Select(c => new RedeemComment(c.ReadStringOrNumber("userId") ?? "", JoinText(c, "commentContent")))
                .Where(c => c.UserId.Length > 0)
                .ToList(),
            data.ReadBool("hasNext") == true || data.ReadStringOrNumber("hasNext") == "1"));

    // 每个版本都有，标题写着时间或者“预告”
    public static bool IsPreview(RedeemPost post) =>
        ReadStart(post.Title) is not null || (post.Title.Contains("前瞻通讯") && post.Title.Contains("预告"));

    public static bool IsReview(RedeemPost post) => post.Title.Contains("前瞻通讯") && post.Title.Contains("回顾");

    public static DateTimeOffset? ReadStart(string text) => ReadTime(StartPattern().Match(text));

    // 官方文字里的兑换码；没有时返回 null
    public static RedeemCodes? ReadOfficialCodes(IEnumerable<RedeemComment> comments, DateTimeOffset reviewAt)
    {
        foreach (var comment in comments.Where(c => c.IsOfficial && c.Text.Contains("兑换码")))
        {
            var codes = OfficialCodePattern().Matches(comment.Text).Select(m => m.Groups[1].Value).Distinct().ToList();
            if (codes.Count > 0)
            {
                var expiry = ReadTime(OfficialExpiryPattern().Match(comment.Text));
                return new RedeemCodes(codes, expiry ?? EstimateExpiry(reviewAt), IsOfficial: true, IsEstimated: expiry is null);
            }
        }

        return null;
    }

    // 没写有效期时，按前瞻后第二天的 23:59 推算
    public static DateTimeOffset EstimateExpiry(DateTimeOffset reviewAt) =>
        new(RedeemPlanner.Day(reviewAt).AddDays(2).ToDateTime(new TimeOnly(23, 59)), RedeemPlanner.ServerOffset);

    // 日期不存在时返回 null；24:00 当作第二天 0 点
    public static DateTimeOffset? CreateTime(int year, int month, int day, int hour, int minute)
    {
        if (!DateTime.TryParseExact($"{year:0000}-{month:00}-{day:00}", "yyyy-MM-dd", Invariant, DateTimeStyles.None, out var date)
            || hour > 24 || minute > 59 || (hour == 24 && minute > 0))
        {
            return null;
        }

        return new DateTimeOffset(date.AddHours(hour).AddMinutes(minute), RedeemPlanner.ServerOffset);
    }

    private static DateTimeOffset? ReadTime(Match match) =>
        match.Success
            ? CreateTime(Number(match, 1), Number(match, 2), Number(match, 3), Number(match, 4), Number(match, 5))
            : null;

    private static int Number(Match match, int group) => int.Parse(match.Groups[group].ValueSpan, Invariant);

    private static RedeemPost? ReadPost(JsonElement post) =>
        post.ReadStringOrNumber("postId") is { } id && post.ReadString("postTitle") is { } title
            ? new RedeemPost(id, Tag().Replace(title, ""), ReadMilliseconds(post))
            : null;

    private static DateTimeOffset? ReadMilliseconds(JsonElement post) =>
        post.ReadLongOrText("shelveTime") is { } time and > 0 && time < DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()
            ? DateTimeOffset.FromUnixTimeMilliseconds(time)
            : null;

    private static string JoinText(JsonElement element, string name) =>
        Tag().Replace(string.Join('\n', element.ReadObjects(name).Select(b => b.ReadString("content")).Where(c => !string.IsNullOrEmpty(c))), " ");

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();

    // “4.0版本前瞻通讯将于2026年12月11日19:00正式播出”
    [GeneratedRegex(@"前瞻(?:特别)?通讯将于\s*(\d{4})年(\d{1,2})月(\d{1,2})日\s*(\d{1,2})[:：](\d{2})")]
    private static partial Regex StartPattern();

    [GeneratedRegex("【([A-Za-z0-9]{4,24})】")]
    private static partial Regex OfficialCodePattern();

    [GeneratedRegex(@"有效期至\s*(\d{4})年(\d{1,2})月(\d{1,2})日\s*(\d{1,2})[:：](\d{2})")]
    private static partial Regex OfficialExpiryPattern();

    private static T? Read<T>(string json, Func<JsonElement, T?> read)
        where T : class
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object && root.ReadInt("code") == 200 && root.ReadObject("data") is { } data
                ? read(data)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
