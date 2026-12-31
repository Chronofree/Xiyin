using System.Globalization;
using Xiyin.Core.Community;

namespace Xiyin.Core.Redeem;

// 社区公开的内容，不登录、不带登录信息；返回原文 JSON，失败时抛出 HttpRequestException 或 OperationCanceledException
public interface IRedeemApi
{
    // 搜索前瞻通讯的帖子
    Task<string> SearchAsync();

    // 官方最近发的帖子
    Task<string> ListAsync();

    Task<string> PostAsync(string postId);

    Task<string> CommentsAsync(string postId, bool officialOnly, int page);
}

public sealed class RedeemApi(HttpClient http) : IRedeemApi
{
    public const int CommentPageSize = 50;

    private const string Version = "2.2.0";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    // 随机生成，每次启动都不同，不能用来识别用户
    private readonly string _deviceId = Guid.NewGuid().ToString();

    public Task<string> SearchAsync() => SendAsync("/forum/search/v2/post", new()
    {
        ["keyword"] = "前瞻通讯",
        ["gameId"] = CommunityApi.GameId,
        ["pageIndex"] = "1",
        ["pageSize"] = "20",
    });

    public Task<string> ListAsync() => SendAsync("/forum/companyEvent/findEventList", new()
    {
        ["eventType"] = "2",
        ["gameId"] = CommunityApi.GameId,
        ["pageSize"] = "50",
    });

    public Task<string> PostAsync(string postId) => SendAsync("/forum/getPostDetail", new()
    {
        ["postId"] = postId,
        ["showOrderType"] = "2",
        ["isOnlyPublisher"] = "0",
    });

    public Task<string> CommentsAsync(string postId, bool officialOnly, int page) => SendAsync("/forum/comment/getPostCommentListV2", new()
    {
        ["postId"] = postId,
        ["showOrderType"] = "2",
        ["isOnlyPublisher"] = officialOnly ? "1" : "0",
        ["pageIndex"] = page.ToString(Invariant),
        ["pageSize"] = CommentPageSize.ToString(Invariant),
    });

    private async Task<string> SendAsync(string path, Dictionary<string, string> form)
    {
        using var timeout = new CancellationTokenSource(RequestTimeout);
        using var request = new HttpRequestMessage(HttpMethod.Post, CommunityApi.BaseUrl + path) { Content = new FormUrlEncodedContent(form) };
        request.Headers.Add("source", "h5");
        request.Headers.Add("version", Version);
        request.Headers.Add("devCode", _deviceId);
        request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        using var response = await http.SendAsync(request, timeout.Token);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(timeout.Token);
    }
}
