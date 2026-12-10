using Xiyin.Core.Common;

namespace Xiyin.Tests.Common;

public sealed class LoadingGateTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly TaskCompletionSource _delay = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly LoadingGate _gate;
    private CancellationToken _delayToken;

    public LoadingGateTests()
    {
        _gate = new LoadingGate(token =>
        {
            _delayToken = token;
            return _delay.Task;
        });
    }

    private static TaskCompletionSource NewWork() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task 读取已经完成_不显示加载中()
    {
        var shown = false;
        var version = _gate.Begin();

        await _gate.ShowLoadingIfSlowAsync(version, Task.CompletedTask, () => shown = true);

        Assert.False(shown);
    }

    [Fact]
    public async Task 等待结束时还没读完_显示加载中()
    {
        var shown = false;
        var version = _gate.Begin();
        var waiting = _gate.ShowLoadingIfSlowAsync(version, NewWork().Task, () => shown = true);

        _delay.SetResult();
        await waiting.WaitAsync(Wait);

        Assert.True(shown);
    }

    [Fact]
    public async Task 等待结束前读完_不显示加载中_并取消等待()
    {
        var shown = false;
        var work = NewWork();
        var version = _gate.Begin();
        var waiting = _gate.ShowLoadingIfSlowAsync(version, work.Task, () => shown = true);

        work.SetResult();
        await waiting.WaitAsync(Wait);

        Assert.False(shown);
        Assert.True(_delayToken.IsCancellationRequested);
    }

    [Fact]
    public async Task 读取出错_不显示也不抛出()
    {
        var shown = false;
        var work = NewWork();
        var version = _gate.Begin();
        var waiting = _gate.ShowLoadingIfSlowAsync(version, work.Task, () => shown = true);

        work.SetException(new IOException("读取失败"));
        await waiting.WaitAsync(Wait);

        Assert.False(shown);
    }

    [Fact]
    public async Task 等待期间开始了新的读取_旧的不显示()
    {
        var shown = false;
        var version = _gate.Begin();
        var waiting = _gate.ShowLoadingIfSlowAsync(version, NewWork().Task, () => shown = true);

        _gate.Begin();
        _delay.SetResult();
        await waiting.WaitAsync(Wait);

        Assert.False(shown);
    }

    [Fact]
    public async Task 作废后_不显示()
    {
        var shown = false;
        var version = _gate.Begin();
        var waiting = _gate.ShowLoadingIfSlowAsync(version, NewWork().Task, () => shown = true);

        _gate.Invalidate();
        _delay.SetResult();
        await waiting.WaitAsync(Wait);

        Assert.False(shown);
    }

    [Fact]
    public void 只认最后一次读取()
    {
        var first = _gate.Begin();
        var second = _gate.Begin();

        Assert.False(_gate.IsCurrent(first));
        Assert.True(_gate.IsCurrent(second));
    }

    [Fact]
    public async Task 用系统时钟_超时后显示加载中()
    {
        var shown = false;
        var gate = new LoadingGate(TimeProvider.System, TimeSpan.FromMilliseconds(50));
        var version = gate.Begin();

        await gate.ShowLoadingIfSlowAsync(version, NewWork().Task, () => shown = true).WaitAsync(Wait);

        Assert.True(shown);
    }
}