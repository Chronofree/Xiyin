using System.Text.Json;
using Xiyin.Core.Redeem;

namespace Xiyin.Tests.Redeem;

// 和社区返回的结构相同，玩家 ID 是假的
public static class RedeemSamples
{
    public const string Preview40 = "《鸣潮》年度篇章启幕，4.0版本<em>前瞻通讯</em>预告";
    public const string Preview40Text = "<p>4.0版本前瞻通讯将于2026年12月11日19:00正式播出</p>";
    public const string Review40 = "《鸣潮》4.0版本前瞻通讯内容回顾";
    public const string Official40 =
        "《鸣潮》4.0版本前瞻通讯兑换码：【NEWFEDERATION】、【CHAPTEROFTHEYEAR】、【MECHREADY】请查收，兑换码有效期至2026年12月14日00:00";

    public static DateTimeOffset Time(int month, int day, int hour, int minute = 0) =>
        new(2026, month, day, hour, minute, 0, TimeSpan.FromHours(8));

    public static (string Id, string Title, string UserId, DateTimeOffset At) Post(string id, string title, DateTimeOffset at) =>
        (id, title, RedeemParser.OfficialUserId, at);

    // name：搜索是 postList，官方列表是 list
    public static string Posts(string name, params (string Id, string Title, string UserId, DateTimeOffset At)[] posts) =>
        Reply(new Dictionary<string, object>
        {
            [name] = posts.Select(p => new { postId = p.Id, postTitle = p.Title, userId = p.UserId, shelveTime = p.At.ToUnixTimeMilliseconds() }),
        });

    public static string PostText(string text) =>
        Reply(new { postDetail = new { postContent = new object[] { new { contentType = 2 }, new { content = text } } } });

    public static string Comments(params (string UserId, string Text)[] comments) => CommentPage(false, comments);

    public static string CommentPage(bool hasNext, params (string UserId, string Text)[] comments) =>
        Reply(new
        {
            postCommentList = comments.Select(c => new { userId = c.UserId, commentContent = new[] { new { content = c.Text } } }),
            hasNext = hasNext ? 1 : 0,
        });

    // 几个不同的人发了同样的内容
    public static (string UserId, string Text)[] People(int first, int count, string text) =>
        Enumerable.Range(first, count).Select(i => ($"{100000000 + i}", text)).ToArray();

    private static string Reply(object data) => JsonSerializer.Serialize(new { code = 200, data });
}
