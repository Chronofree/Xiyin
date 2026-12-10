using System.Net;
using System.Text;
using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class CommunityDataApiTests
{
    private static readonly CommunityCredential Credential = new("tok-1", "dev-1");
    private static readonly CommunityRole Role = new("12345678", "100123456", "漂泊者");
    private static readonly AccessToken Token = new("bat-1");

    [Fact]
    public async Task 刷新_先刷新小组件再刷新角色数据()
    {
        var handler = new RecordingHandler(_ => """{"code":200,"msg":"请求成功","data":true}""");
        var api = new CommunityApi(new HttpClient(handler));

        var result = await api.RefreshGameDataAsync(Credential, Role, Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, handler.Requests.Count);

        var widget = handler.Requests[0];
        Assert.Equal(CommunityApi.WidgetRefreshUrl, widget.Url);
        Assert.Equal("tok-1", widget.Header("token"));
        Assert.Null(widget.Header("B-At"));

        var role = handler.Requests[1];
        Assert.Equal(CommunityApi.RoleRefreshUrl, role.Url);
        Assert.Equal("bat-1", role.Header("B-At"));
        Assert.Equal("dev-1", role.Header("Devcode"));
        Assert.Equal("dev-1", role.Header("Did"));
        Assert.Null(role.Header("token"));
        Assert.Equal("multipart/form-data", role.MediaType);
        Assert.Contains("name=\"roleId\"\r\n\r\n100123456\r\n", role.Body);
        Assert.Contains("name=\"gameId\"\r\n\r\n3\r\n", role.Body);
    }

    [Fact]
    public async Task 刷新_第一步登录失效_不再发第二个请求()
    {
        var handler = new RecordingHandler(_ => """{"code":220,"msg":"请重新登录"}""");
        var api = new CommunityApi(new HttpClient(handler));

        var result = await api.RefreshGameDataAsync(Credential, Role, Token);

        Assert.Equal(CommunityApiStatus.LoginExpired, result.Status);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task 每日数据_地址带角色_带token和访问令牌_返回data原文()
    {
        var handler = new RecordingHandler(_ => """{"code":200,"data":{"serverTime":1,"roleId":"100123456"}}""");
        var api = new CommunityApi(new HttpClient(handler));

        var result = await api.GetDailyDataAsync(Credential, Role, Token);

        Assert.Equal("""{"serverTime":1,"roleId":"100123456"}""", result.Value);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(CommunityApi.DailyDataUrl(Role), request.Url);
        Assert.Contains("roleId=100123456", request.Url);
        Assert.Equal("tok-1", request.Header("token"));
        Assert.Equal("bat-1", request.Header("B-At"));
    }

    [Fact]
    public async Task 基本数据_data是JSON字符串_返回里面的内容()
    {
        var handler = new RecordingHandler(_ => """{"code":200,"data":"{\"level\":80}"}""");
        var api = new CommunityApi(new HttpClient(handler));

        var result = await api.GetBaseDataAsync(Credential, Role, Token);

        Assert.Equal("""{"level":80}""", result.Value);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(CommunityApi.BaseDataUrl, request.Url);
        Assert.Null(request.Header("token"));
        Assert.Contains("name=\"serverId\"", request.Body);
    }

    [Theory]
    [InlineData("""{"code":200,"data":"null"}""")]
    [InlineData("""{"code":200,"data":null}""")]
    [InlineData("""{"code":200,"data":[1]}""")]
    public void 数据为空或不是对象_InvalidResponse(string json)
    {
        Assert.Equal(CommunityApiStatus.InvalidResponse, CommunityParser.ParseDataJson(json).Status);
    }

    private sealed record Recorded(string Url, string Body, string? MediaType, Dictionary<string, string> Headers)
    {
        public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;
    }

    private sealed class RecordingHandler(Func<HttpRequestMessage, string> respond) : HttpMessageHandler
    {
        public List<Recorded> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new Recorded(request.RequestUri!.ToString(), body, request.Content?.Headers.ContentType?.MediaType, headers));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(respond(request), Encoding.UTF8, "application/json"),
            };
        }
    }
}
