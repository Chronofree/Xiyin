using System.Net.Http.Headers;

namespace Xiyin.Core.Resource;

// 下载节点测速：同时从每个节点下载同一个文件的开头，数据用完就丢
public sealed class CdnProbe(HttpClient http, TimeSpan? timeout = null, TimeProvider? time = null)
{
    // 每个节点最多下载这么多
    public const int SampleBytes = 16 * 1024 * 1024;

    // 刚开始下载时还在提速，这段时间不算
    private static readonly TimeSpan WarmUp = TimeSpan.FromSeconds(1);

    // 去掉提速阶段后至少剩这么久才单独算
    private static readonly TimeSpan MinimumSpan = TimeSpan.FromMilliseconds(200);

    // 连接和下载各最多等这么久，到时按已收到的算
    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(3);
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public async Task<IReadOnlyList<CdnSpeed>> MeasureAsync(
        IReadOnlyList<string> cdns, string baseUrl, ResourceFile file, CancellationToken cancellationToken) =>
        await Task.WhenAll(cdns.Select(cdn => MeasureAsync(cdn, baseUrl, file, cancellationToken)));

    private async Task<CdnSpeed> MeasureAsync(string cdn, string baseUrl, ResourceFile file, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_timeout);
        var meter = new Meter(_time);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, ResourceUrls.Build(cdn, baseUrl, file.Dest));
            request.Headers.Range = new RangeHeaderValue(0, Math.Min(file.Size, SampleBytes) - 1);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            response.EnsureSuccessStatusCode();

            // 连上之后重新计时，建立连接的时间不算进速度
            limit.CancelAfter(_timeout);
            meter.Start();
            await using var input = await response.Content.ReadAsStreamAsync(limit.Token);
            var buffer = new byte[64 * 1024];
            int read;
            while (meter.Received < SampleBytes && (read = await input.ReadAsync(buffer, limit.Token)) > 0)
            {
                meter.Add(read);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception e) when (e is HttpRequestException or IOException && !cancellationToken.IsCancellationRequested)
        {
            return new CdnSpeed(cdn, 0);
        }

        return new CdnSpeed(cdn, meter.Speed());
    }

    // 下载超过 1 秒时只算 1 秒之后的部分，更快下完的按全部算
    private sealed class Meter(TimeProvider time)
    {
        private DateTimeOffset _start;
        private DateTimeOffset? _warmAt;
        private long _warmBytes;

        public long Received { get; private set; }

        public void Start() => _start = time.GetUtcNow();

        public void Add(int bytes)
        {
            Received += bytes;
            var now = time.GetUtcNow();
            if (_warmAt is null && now - _start >= WarmUp)
            {
                _warmAt = now;
                _warmBytes = Received;
            }
        }

        public double Speed()
        {
            if (Received == 0)
            {
                return 0;
            }

            var now = time.GetUtcNow();
            return _warmAt is { } warm && now - warm >= MinimumSpan
                ? Rate(Received - _warmBytes, now - warm)
                : Rate(Received, now - _start);
        }

        private static double Rate(long bytes, TimeSpan span) => bytes / Math.Max(span.TotalSeconds, 0.001);
    }
}
