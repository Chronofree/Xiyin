using System.Net;
using System.Text;
using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class CommunityBriefingApiTests
{
    private static readonly CommunityCredential Credential = new("tok-1", "dev-1");
    private static readonly CommunityRole Role = new("12345678", "100123456", "漂泊者");
    private static readonly AccessToken Token = new("bat-1");

    [Fact]
    public async Task 期数列表_GET_只带token_没有正文()
    {
        var handler = new RecordingHandler("""{"code":200,"data":{"weeks":[]}}""");
        var api = new CommunityApi(new HttpClient(handler));

        var result = await api.GetBriefingPeriodsAsync(Credential);

        Assert.Equal("""{"weeks":[]}""", result.Value);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("GET", request.Method);
        Assert.Equal(CommunityApi.BriefingPeriodsUrl, request.Url);
        Assert.Equal("tok-1", request.Header("token"));
        Assert.Null(request.Header("B-At"));
        Assert.Null(request.MediaType);
    }

    [Theory]
    [InlineData(BriefingKind.Week, "week")]
    [InlineData(BriefingKind.Month, "month")]
    [InlineData(BriefingKind.Version, "version")]
    public async Task 明细_表单带期数和角色_带token和访问令牌(BriefingKind kind, string path)
    {
        var handler = new RecordingHandler("""{"code":200,"data":{"itemList":[]}}""");
        var api = new CommunityApi(new HttpClient(handler));

        await api.GetBriefingAsync(Credential, Role, Token, kind, 202611);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("POST", request.Method);
        Assert.EndsWith("/aki/resource/" + path, request.Url);
        Assert.Equal("period=202611&roleId=100123456&serverId=" + CommunityApi.ServerId, request.Body);
        Assert.Equal("application/x-www-form-urlencoded", request.MediaType);
        Assert.Equal("tok-1", request.Header("token"));
        Assert.Equal("bat-1", request.Header("B-At"));
    }

    private sealed record Recorded(string Method, string Url, string Body, string? MediaType, Dictionary<string, string> Headers)
    {
        public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;
    }

    private sealed class RecordingHandler(string response) : HttpMessageHandler
    {
        public List<Recorded> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new Recorded(
                request.Method.Method, request.RequestUri!.ToString(), body, request.Content?.Headers.ContentType?.MediaType, headers));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(response, Encoding.UTF8, "application/json"),
            };
        }
    }
}
