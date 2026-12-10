using System.Net;
using System.Text;
using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class CommunityTowerApiTests
{
    private static readonly CommunityCredential Credential = new("tok-1", "dev-1");
    private static readonly CommunityRole Role = new("12345678", "100123456", "漂泊者");
    private static readonly AccessToken Token = new("bat-1");

    [Fact]
    public async Task 逆境深塔_表单带gameId_访问令牌_不带token()
    {
        var handler = new RecordingHandler("""{"code":200,"data":"{\"isUnlock\":true}"}""");
        var api = new CommunityApi(new HttpClient(handler));

        var result = await api.GetTowerDataAsync(Credential, Role, Token, TowerKind.Adversity);

        Assert.Equal("""{"isUnlock":true}""", result.Value);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(CommunityApi.AdversityUrl, request.Url);
        Assert.Equal("multipart/form-data", request.MediaType);
        Assert.Contains("name=\"roleId\"\r\n\r\n100123456\r\n", request.Body);
        Assert.Contains("name=\"gameId\"\r\n\r\n3\r\n", request.Body);
        Assert.Equal("bat-1", request.Header("B-At"));
        Assert.Equal("dev-1", request.Header("Did"));
        Assert.Null(request.Header("token"));
    }

    [Fact]
    public async Task 终焉矩阵_表单不带gameId()
    {
        var handler = new RecordingHandler("""{"code":200,"data":"{}"}""");
        var api = new CommunityApi(new HttpClient(handler));

        await api.GetTowerDataAsync(Credential, Role, Token, TowerKind.Matrix);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(CommunityApi.MatrixUrl, request.Url);
        Assert.Contains("name=\"serverId\"", request.Body);
        Assert.DoesNotContain("name=\"gameId\"", request.Body);
    }

    [Fact]
    public async Task 冥歌海墟_参数在地址里_表单为空()
    {
        var handler = new RecordingHandler("""{"code":10902,"data":{"isUnlock":true}}""");
        var api = new CommunityApi(new HttpClient(handler));

        var result = await api.GetTowerDataAsync(Credential, Role, Token, TowerKind.Slash);

        Assert.True(result.IsSuccess);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(CommunityApi.SlashUrl(Role), request.Url);
        Assert.Contains("roleId=100123456", request.Url);
        Assert.Equal("", request.Body);
        Assert.Equal("bat-1", request.Header("B-At"));
    }

    [Fact]
    public async Task 登录失效_LoginExpired()
    {
        var handler = new RecordingHandler("""{"code":220,"msg":"请重新登录"}""");
        var api = new CommunityApi(new HttpClient(handler));

        var result = await api.GetTowerDataAsync(Credential, Role, Token, TowerKind.Matrix);

        Assert.Equal(CommunityApiStatus.LoginExpired, result.Status);
    }

    private sealed record Recorded(string Url, string Body, string? MediaType, Dictionary<string, string> Headers)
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
            Requests.Add(new Recorded(request.RequestUri!.ToString(), body, request.Content?.Headers.ContentType?.MediaType, headers));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(response, Encoding.UTF8, "application/json"),
            };
        }
    }
}
