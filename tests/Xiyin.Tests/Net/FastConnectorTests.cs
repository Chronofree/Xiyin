using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Xiyin.Core.Net;

namespace Xiyin.Tests.Net;

public sealed class FastConnectorTests
{
    private sealed class Handle(string name) : IDisposable
    {
        public string Name { get; } = name;

        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }

    // 一直不返回，直到被取消
    private static async Task<Handle> Hang(CancellationToken token)
    {
        await Task.Delay(Timeout.Infinite, token);
        throw new InvalidOperationException();
    }

    private static Func<CancellationToken, Task<Handle>> After(int milliseconds, Handle handle) =>
        async _ =>
        {
            await Task.Delay(milliseconds);
            return handle;
        };

    private static Func<CancellationToken, Task<Handle>> Fail() =>
        _ => Task.FromException<Handle>(new SocketException((int)SocketError.ConnectionRefused));

    [Fact]
    public async Task 第一个地址卡住_到了间隔就连下一个_卡住的被取消()
    {
        var cancelled = false;
        async Task<Handle> HangAndWatch(CancellationToken token)
        {
            try
            {
                return await Hang(token);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
                throw;
            }
        }

        var watch = Stopwatch.StartNew();
        var result = await StaggeredRace.FirstAsync<Handle>(
            [HangAndWatch, After(0, new Handle("b"))], TimeSpan.FromMilliseconds(100), default);

        Assert.Equal("b", result.Name);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3));
        await Task.Delay(100);
        Assert.True(cancelled);
    }

    [Fact]
    public async Task 第一个失败_马上连下一个_不等间隔()
    {
        var watch = Stopwatch.StartNew();

        var result = await StaggeredRace.FirstAsync<Handle>(
            [Fail(), After(0, new Handle("b"))], TimeSpan.FromSeconds(30), default);

        Assert.Equal("b", result.Name);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task 全部失败_报错()
    {
        await Assert.ThrowsAnyAsync<Exception>(() =>
            StaggeredRace.FirstAsync<Handle>([Fail(), Fail()], TimeSpan.FromMilliseconds(10), default));
    }

    [Fact]
    public async Task 晚到的成功结果_被释放()
    {
        var late = new Handle("late");
        var early = new Handle("early");

        var result = await StaggeredRace.FirstAsync<Handle>(
            [After(300, late), After(0, early)], TimeSpan.FromMilliseconds(10), default);

        Assert.Same(early, result);
        await Task.Delay(800);
        Assert.True(late.Disposed);
        Assert.False(early.Disposed);
    }

    [Fact]
    public async Task 外部取消_立即停止()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            StaggeredRace.FirstAsync<Handle>([Hang, Hang], TimeSpan.FromSeconds(30), cancel.Token));
    }

    [Fact]
    public async Task 连接本机_成功()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var connector = new FastConnector((_, _) => Task.FromResult(new[] { IPAddress.Loopback }));

        using var socket = await connector.ConnectSocketAsync("example.invalid", port, default);

        Assert.True(socket.Connected);
    }

    [Fact]
    public async Task 解析不到地址_报错()
    {
        var connector = new FastConnector((_, _) => Task.FromResult(Array.Empty<IPAddress>()));

        await Assert.ThrowsAsync<SocketException>(() => connector.ConnectSocketAsync("example.invalid", 443, default));
    }

    [Fact]
    public async Task 所有地址都连不上_改用默认方式再连一次()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var closed = ClosedPort();
        var fallbackCalls = 0;
        var connector = new FastConnector(
            (_, _) => Task.FromResult(new[] { IPAddress.Loopback, IPAddress.Loopback }),
            TimeSpan.FromMilliseconds(10),
            fallback: async (_, _, token) =>
            {
                fallbackCalls++;
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
                await socket.ConnectAsync(IPAddress.Loopback, port, token);
                return socket;
            });

        using var result = await connector.ConnectSocketAsync("example.invalid", closed, default);

        Assert.True(result.Connected);
        Assert.Equal(1, fallbackCalls);
    }

    [Fact]
    public async Task 外部取消_不再用默认方式重连()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        var fallbackCalls = 0;
        var connector = new FastConnector(
            (_, _) => Task.FromResult(new[] { IPAddress.Loopback }),
            fallback: (_, _, _) =>
            {
                fallbackCalls++;
                throw new InvalidOperationException();
            });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            connector.ConnectSocketAsync("example.invalid", ClosedPort(), cancel.Token));
        Assert.Equal(0, fallbackCalls);
    }

    [Fact]
    public void 错误汇总_按种类计数()
    {
        var error = new AggregateException(
            new OperationCanceledException(),
            new OperationCanceledException(),
            new SocketException((int)SocketError.ConnectionRefused));

        Assert.Equal("超时 2 个，拒绝连接 1 个", FastConnector.Describe(error));
    }

    // 先占一个端口再放掉，用来得到一个没人监听的端口
    private static int ClosedPort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }
}