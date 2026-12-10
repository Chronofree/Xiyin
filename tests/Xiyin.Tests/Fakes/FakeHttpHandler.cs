using System.Net;

namespace Xiyin.Tests.Fakes;

/// <summary>
/// 假的网络：按地址返回预先准备好的内容，没准备的地址返回 404
/// FailFirst：前几次请求一律返回 503（服务暂时不可用），用来模拟网络时好时坏
/// </summary>
public sealed class FakeHttpHandler(Dictionary<string, (HttpStatusCode Status, string Body)> responses) : HttpMessageHandler
{
    /// <summary>按顺序记录请求过的地址，用来检查“有没有发请求”</summary>
    public List<string> RequestedUrls { get; } = [];

    public int FailFirst { get; init; }

    // 设置后，请求等它完成才返回，用来模拟请求还没结束
    public Task? Gate { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.ToString();
        int count;
        lock (RequestedUrls)
        {
            RequestedUrls.Add(url);
            count = RequestedUrls.Count;
        }

        if (Gate is { } gate)
        {
            await gate.WaitAsync(cancellationToken);
        }

        if (count <= FailFirst)
        {
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }

        var (status, body) = responses.TryGetValue(url, out var response) ? response : (HttpStatusCode.NotFound, "");
        return new HttpResponseMessage(status) { Content = new StringContent(body) };
    }
}