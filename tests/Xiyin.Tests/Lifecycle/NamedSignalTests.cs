using Xiyin.Core.Lifecycle;

namespace Xiyin.Tests.Lifecycle;

public sealed class NamedSignalTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static string NewName() => $@"Local\Xiyin.Test.{Guid.NewGuid():N}";

    [Fact]
    public void 广播_另一个实例发出_监听者收到()
    {
        var name = NewName();
        using var received = new ManualResetEventSlim();
        using var listener = NamedSignal.Broadcast(name);
        using var sender = NamedSignal.Broadcast(name);

        listener.Listen(received.Set);
        sender.Set();

        Assert.True(received.Wait(Timeout));
    }

    [Fact]
    public void 广播_两个监听者都收到_且各只收到一次()
    {
        var name = NewName();
        var firstCount = 0;
        var secondCount = 0;
        using var bothReceived = new CountdownEvent(2);
        using var first = NamedSignal.Broadcast(name);
        using var second = NamedSignal.Broadcast(name);

        first.Listen(() =>
        {
            Interlocked.Increment(ref firstCount);
            bothReceived.Signal();
        });
        second.Listen(() =>
        {
            Interlocked.Increment(ref secondCount);
            bothReceived.Signal();
        });
        first.Set();

        Assert.True(bothReceived.Wait(Timeout));
        Thread.Sleep(200);
        Assert.Equal(1, firstCount);
        Assert.Equal(1, secondCount);
    }

    [Fact]
    public void 单次通知_每发一次收到一次()
    {
        var name = NewName();
        using var received = new SemaphoreSlim(0);
        using var listener = NamedSignal.Pulse(name);
        using var sender = NamedSignal.Pulse(name);

        listener.Listen(() => received.Release());

        sender.Set();
        Assert.True(received.Wait(Timeout));

        sender.Set();
        Assert.True(received.Wait(Timeout));
    }

    [Fact]
    public void 发出前已重置_监听者收不到旧的通知()
    {
        var name = NewName();
        using var received = new ManualResetEventSlim();
        using var sender = NamedSignal.Broadcast(name);
        sender.Set();
        sender.Reset();
        using var listener = NamedSignal.Broadcast(name);

        listener.Listen(received.Set);

        Assert.False(received.Wait(TimeSpan.FromMilliseconds(300)));
    }

    [Fact]
    public void 同一个实例重复监听_报错()
    {
        using var signal = NamedSignal.Pulse(NewName());
        signal.Listen(() => { });

        Assert.Throws<InvalidOperationException>(() => signal.Listen(() => { }));
    }

    [Fact]
    public void 释放后_迟到的通知不再调用回调()
    {
        var name = NewName();
        var count = 0;
        using var sender = NamedSignal.Pulse(name);
        var listener = NamedSignal.Pulse(name);
        listener.Listen(() => Interlocked.Increment(ref count));

        listener.Dispose();
        sender.Set();
        Thread.Sleep(300);

        Assert.Equal(0, count);
    }
}