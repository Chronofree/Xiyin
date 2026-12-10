using System.Net;
using System.Text;
using System.Text.Json;
using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaApiTests
{
    [Fact]
    public void 请求体_包含链接参数和卡池类型()
    {
        using var document = JsonDocument.Parse(GachaApi.BuildBody(GachaSamples.Link, 3));
        var root = document.RootElement;

        Assert.Equal("100000001", root.GetProperty("playerId").GetString());
        Assert.Equal("rec0001", root.GetProperty("recordId").GetString());
        Assert.Equal("pool0001", root.GetProperty("cardPoolId").GetString());
        Assert.Equal(3, root.GetProperty("cardPoolType").GetInt32());
        Assert.Equal("svr0001", root.GetProperty("serverId").GetString());
        Assert.Equal("zh-Hans", root.GetProperty("languageCode").GetString());
    }

    [Fact]
    public async Task 成功_POST到查询地址_带JSON类型()
    {
        var handler = new StubHandler(_ => Respond(HttpStatusCode.OK, GachaSamples.SuccessJson));
        var api = new GachaApi(new HttpClient(handler));

        var result = await api.QueryAsync(GachaSamples.Link, 1);

        Assert.Equal(GachaApiStatus.Success, result.Status);
        Assert.Equal(3, result.Items.Count);
        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal(GachaApi.QueryUrl, handler.Url);
        Assert.Equal("application/json", handler.MediaType);
        Assert.Contains("\"cardPoolType\":1", handler.Body);
    }

    [Fact]
    public async Task HTTP状态码不是200_HttpError()
    {
        var api = new GachaApi(new HttpClient(new StubHandler(_ => Respond(HttpStatusCode.BadGateway, ""))));

        var result = await api.QueryAsync(GachaSamples.Link, 1);

        Assert.Equal(GachaApiStatus.HttpError, result.Status);
        Assert.Equal(502, result.Code);
    }

    [Fact]
    public async Task 断网_NetworkError()
    {
        var api = new GachaApi(new HttpClient(new StubHandler(_ => throw new HttpRequestException("断网"))));

        Assert.Equal(GachaApiStatus.NetworkError, (await api.QueryAsync(GachaSamples.Link, 1)).Status);
    }

    [Fact]
    public async Task 请求超时_Timeout()
    {
        var api = new GachaApi(new HttpClient(new StubHandler(_ => throw new TaskCanceledException())));

        Assert.Equal(GachaApiStatus.Timeout, (await api.QueryAsync(GachaSamples.Link, 1)).Status);
    }

    [Fact]
    public async Task 调用方取消_抛出取消异常()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        var api = new GachaApi(new HttpClient(new StubHandler(_ => Respond(HttpStatusCode.OK, GachaSamples.SuccessJson))));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => api.QueryAsync(GachaSamples.Link, 1, cancel.Token));
    }

    private static HttpResponseMessage Respond(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }

        public string? Url { get; private set; }

        public string? MediaType { get; private set; }

        public string Body { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Method = request.Method;
            Url = request.RequestUri?.ToString();
            MediaType = request.Content?.Headers.ContentType?.MediaType;
            Body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            return respond(request);
        }
    }
}