using System.Net;
using System.Net.Http.Headers;

namespace Xiyin.Tests.Fakes;

// 假的下载服务器：按地址返回文件，支持范围请求；可以让某个服务器出错或卡住
public sealed class FakeFileServer : HttpMessageHandler
{
    // 键是转义后的完整地址
    public Dictionary<string, byte[]> Files { get; } = [];

    public List<(string Url, RangeHeaderValue? Range)> Requests { get; } = [];

    public HashSet<string> FailingHosts { get; } = [];

    public HashSet<string> StallingHosts { get; } = [];

    // 返回前改掉内容，模拟数据损坏
    public Func<byte[], byte[]>? Tamper { get; set; }

    public bool IgnoreRange { get; set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        lock (Requests)
        {
            Requests.Add((uri.AbsoluteUri, request.Headers.Range));
        }

        if (FailingHosts.Contains(uri.Host))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }

        if (!Files.TryGetValue(uri.AbsoluteUri, out var data))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        if (Tamper is not null)
        {
            data = Tamper(data);
        }

        if (StallingHosts.Contains(uri.Host))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StallStream()) });
        }

        var range = request.Headers.Range?.Ranges.FirstOrDefault();
        if (range is { From: { } from, To: { } to } && !IgnoreRange)
        {
            var slice = data[(int)from..(int)(to + 1)];
            var response = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(slice) };
            response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, to, data.Length);
            return Task.FromResult(response);
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data) });
    }

    // 一直不给数据，直到被取消
    private sealed class StallStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => 0; set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
