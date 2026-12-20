using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Xiyin.Core.Logging;

namespace Xiyin.Core.Net;

// 建立连接：一个域名有多个地址时错开并行地连，用最先连上的；单个地址最多等一段时间，
// 连不上的地址不会拖住整个请求；全部连不上时改用系统默认方式再连一次
// 连接失败会交给 HttpClient 处理并记日志，调试时不在这里中断
[DebuggerNonUserCode]
public sealed class FastConnector(
    Func<string, CancellationToken, Task<IPAddress[]>>? resolve = null,
    TimeSpan? stagger = null,
    TimeSpan? attemptTimeout = null,
    Func<string, int, CancellationToken, Task<Socket>>? fallback = null)
{
    public static readonly TimeSpan DefaultStagger = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan DefaultAttemptTimeout = TimeSpan.FromSeconds(5);

    public static FastConnector Shared { get; } = new();

    private static readonly TimeSpan SlowThreshold = TimeSpan.FromSeconds(1);

    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve = resolve ?? Dns.GetHostAddressesAsync;
    private readonly TimeSpan _stagger = stagger ?? DefaultStagger;
    private readonly TimeSpan _attemptTimeout = attemptTimeout ?? DefaultAttemptTimeout;
    private readonly Func<string, int, CancellationToken, Task<Socket>> _fallback = fallback ?? ConnectDefaultAsync;

    // 给 SocketsHttpHandler.ConnectCallback 用
    public async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var socket = await ConnectSocketAsync(context.DnsEndPoint.Host, context.DnsEndPoint.Port, cancellationToken);
        return new NetworkStream(socket, ownsSocket: true);
    }

    public async Task<Socket> ConnectSocketAsync(string host, int port, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        IPAddress[] addresses;
        try
        {
            addresses = IPAddress.TryParse(host, out var literal) ? [literal] : await _resolve(host, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Log.Info("网络", $"{host} 解析地址 {watch.ElapsedMilliseconds} 毫秒后被取消");
            throw;
        }

        if (watch.Elapsed > SlowThreshold)
        {
            Log.Info("网络", $"{host} 解析地址用时 {watch.ElapsedMilliseconds} 毫秒");
        }

        if (addresses.Length == 0)
        {
            throw new SocketException((int)SocketError.HostNotFound);
        }

        var attempts = addresses
            .Select(address => (Func<CancellationToken, Task<Socket>>)(token => ConnectOneAsync(address, port, token)))
            .ToList();
        watch.Restart();
        try
        {
            var socket = await StaggeredRace.FirstAsync(attempts, _stagger, cancellationToken);
            if (watch.Elapsed > SlowThreshold)
            {
                Log.Info("网络", $"{host}:{port} 连接用时 {watch.ElapsedMilliseconds} 毫秒，共 {addresses.Length} 个地址，连上的是 {(socket.RemoteEndPoint as IPEndPoint)?.Address}");
            }

            return socket;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Log.Info("网络", $"{host}:{port} 连接 {watch.ElapsedMilliseconds} 毫秒后被取消，共 {addresses.Length} 个地址");
            throw;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            Log.Warning("网络", $"{host}:{port} 的 {addresses.Length} 个地址都没连上（{Describe(ex)}），改用默认方式再连一次");
        }

        return await _fallback(host, port, cancellationToken);
    }

    private async Task<Socket> ConnectOneAsync(IPAddress address, int port, CancellationToken cancellationToken)
    {
        var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_attemptTimeout);
        try
        {
            await socket.ConnectAsync(address, port, timeout.Token);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    // 系统默认方式：逐个地址连，没有单个地址的时限，只受整个请求的超时限制
    private static async Task<Socket> ConnectDefaultAsync(string host, int port, CancellationToken cancellationToken)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(new DnsEndPoint(host, port), cancellationToken);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    // 各地址的错误汇总，比如“超时 6 个，拒绝连接 2 个”
    public static string Describe(Exception ex)
    {
        IEnumerable<Exception> errors = ex is AggregateException all ? all.InnerExceptions : [ex];
        return string.Join("，", errors
            .Select(e => e switch
            {
                OperationCanceledException => "超时",
                SocketException s => s.SocketErrorCode switch
                {
                    SocketError.ConnectionRefused => "拒绝连接",
                    SocketError.NetworkUnreachable or SocketError.HostUnreachable => "网络不可达",
                    _ => s.SocketErrorCode.ToString(),
                },
                _ => e.GetType().Name,
            })
            .GroupBy(kind => kind)
            .Select(group => $"{group.Key} {group.Count()} 个"));
    }
}
