using System.Net;
using System.Text;
using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class CommunityApiTests
{
    private static readonly CommunityCredential Credential = new("tok-1", "dev-1");
    private static readonly CommunityRole Role = new("12345678", "100123456", "漂泊者");

    [Fact]
    public async Task 角色列表_POST_带token和source()
    {
        var handler = new StubHandler(_ => Respond(HttpStatusCode.OK, """{"code":200,"data":[{"userId":1,"roleId":"2","roleName":"a"}]}"""));
        var api = new CommunityApi(new HttpClient(handler));

        var result = await api.GetRolesAsync(Credential);

        Assert.True(result.IsSuccess);
        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal(CommunityApi.RolesUrl, handler.Url);
        Assert.Equal("tok-1", handler.Header("token"));
        Assert.Equal(CommunityApi.Source, handler.Header("source"));
        Assert.Equal("application/x-www-form-urlencoded", handler.MediaType);
    }

    [Fact]
    public async Task 访问令牌_地址带角色_请求头带空的BAt()
    {
        var handler = new StubHandler(_ => Respond(HttpStatusCode.OK, """{"code":200,"data":"{\"accessToken\":\"at\"}"}"""));
        var api = new CommunityApi(new HttpClient(handler));

        var result = await api.RequestAccessTokenAsync(Credential, Role);

        Assert.Equal("at", result.Value!.Value);
        Assert.Equal(CommunityApi.AccessTokenUrl(Role), handler.Url);
        Assert.Contains("roleId=100123456", handler.Url);
        Assert.Contains("userId=12345678", handler.Url);
        Assert.Equal("", handler.Header("B-At"));
        Assert.Equal("tok-1", handler.Header("token"));
    }

    [Fact]
    public async Task 发验证码_H5请求头_表单带手机号和验证结果()
    {
        var handler = new StubHandler(_ => Respond(HttpStatusCode.OK, """{"success":true}"""));
        var api = new CommunityApi(new HttpClient(handler));

        var result = await api.SendSmsCodeAsync("13800138000", """{"lot_number":"a b"}""");

        Assert.True(result.IsSuccess);
        Assert.Equal(CommunityApi.SmsUrl, handler.Url);
        Assert.Equal("h5", handler.Header("source"));
        Assert.Equal(CommunityApi.H5Version, handler.Header("version"));
        Assert.Matches("^[0-9a-f]{32}$", handler.Header("devcode"));
        Assert.Equal("UTF-8", handler.CharSet);
        Assert.Equal("mobile=13800138000&geeTestData=%7B%22lot_number%22%3A%22a%20b%22%7D", handler.Body);
    }

    [Fact]
    public async Task 登录_地址带验证码和设备码_请求头带设备码()
    {
        var handler = new StubHandler(_ => Respond(HttpStatusCode.OK, """{"code":200,"data":{"token":"tok"}}"""));
        var api = new CommunityApi(new HttpClient(handler));

        var result = await api.LoginAsync("13800138000", "123456", "dev1");

        Assert.Equal(new CommunityCredential("tok", "dev1"), result.Value);
        Assert.Equal(CommunityApi.LoginUrl("13800138000", "123456", "dev1"), handler.Url);
        Assert.Contains("code=123456", handler.Url);
        Assert.Equal("dev1", handler.Header("did"));
        Assert.Equal("dev1", handler.Header("devcode"));
        Assert.Equal(CommunityApi.Source, handler.Header("source"));
        Assert.Equal("", handler.Body);
    }

    [Fact]
    public async Task 签到_地址带角色和两位月份_请求头带设备码和token()
    {
        var handler = new StubHandler(_ => Respond(HttpStatusCode.OK, """{"code":200,"msg":"请求成功"}"""));
        var api = new CommunityApi(new HttpClient(handler));

        var result = await api.SignInAsync(Credential, Role, 3);

        Assert.Equal(SignInOutcome.Signed, result.Value);
        Assert.Equal(CommunityApi.SignInUrl(Role, 3), handler.Url);
        Assert.Contains("reqMonth=03", handler.Url);
        Assert.Contains("roleId=100123456", handler.Url);
        Assert.Contains("userId=12345678", handler.Url);
        Assert.Equal("dev-1", handler.Header("devcode"));
        Assert.Equal("tok-1", handler.Header("token"));
        Assert.Equal(CommunityApi.Source, handler.Header("source"));
        Assert.NotNull(handler.Header("origin"));
    }

    [Fact]
    public async Task 签到状态和签到记录_各自的地址()
    {
        var handler = new StubHandler(_ => Respond(HttpStatusCode.OK, """{"code":200,"data":{"isSigIn":true}}"""));
        var api = new CommunityApi(new HttpClient(handler));

        Assert.True((await api.GetSignStatusAsync(Credential, Role)).Value!.SignedToday);
        Assert.Equal(CommunityApi.SignStatusUrl(Role), handler.Url);

        await api.GetSignRecordsAsync(Credential, Role);
        Assert.Equal(CommunityApi.SignRecordsUrl(Role), handler.Url);
        Assert.NotEqual(CommunityApi.SignStatusUrl(Role), CommunityApi.SignRecordsUrl(Role));
    }

    [Fact]
    public async Task HTTP状态码不是200_HttpError()
    {
        var api = new CommunityApi(new HttpClient(new StubHandler(_ => Respond(HttpStatusCode.BadGateway, ""))));

        var result = await api.GetRolesAsync(Credential);

        Assert.Equal(CommunityApiStatus.HttpError, result.Status);
        Assert.Equal(502, result.Code);
    }

    [Fact]
    public async Task 断网_NetworkError()
    {
        var api = new CommunityApi(new HttpClient(new StubHandler(_ => throw new HttpRequestException("断网"))));

        Assert.Equal(CommunityApiStatus.NetworkError, (await api.GetRolesAsync(Credential)).Status);
    }

    [Fact]
    public async Task 请求超时_Timeout()
    {
        var api = new CommunityApi(new HttpClient(new StubHandler(_ => throw new TaskCanceledException())));

        Assert.Equal(CommunityApiStatus.Timeout, (await api.RequestAccessTokenAsync(Credential, Role)).Status);
    }

    [Fact]
    public async Task 调用方取消_抛出取消异常()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        var api = new CommunityApi(new HttpClient(new StubHandler(_ => Respond(HttpStatusCode.OK, "{}"))));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => api.GetRolesAsync(Credential, cancel.Token));
    }

    private static HttpResponseMessage Respond(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        private HttpRequestMessage? _request;

        public HttpMethod? Method => _request?.Method;

        public string? Url => _request?.RequestUri?.ToString();

        public string? MediaType { get; private set; }

        public string? CharSet { get; private set; }

        public string Body { get; private set; } = "";

        public string? Header(string name) =>
            _request is not null && _request.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _request = request;
            MediaType = request.Content?.Headers.ContentType?.MediaType;
            CharSet = request.Content?.Headers.ContentType?.CharSet;
            Body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            return respond(request);
        }
    }
}
