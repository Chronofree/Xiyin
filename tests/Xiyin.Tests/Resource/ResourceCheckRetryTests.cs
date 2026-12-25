using Xiyin.Core.Resource;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class ResourceCheckRetryTests
{
    private readonly FakeResourceCheckService _checks = new();
    private readonly List<double> _minutes = [];
    private readonly ResourceCheckRetry _retry;
    private TaskCompletionSource _wait = new();
    private bool _busy;

    public ResourceCheckRetryTests()
    {
        _retry = new ResourceCheckRetry(_checks, () => _busy, Delay);
    }

    // 记下间隔，等测试手动放行
    private Task Delay(TimeSpan span, CancellationToken token)
    {
        _minutes.Add(span.TotalMinutes);
        var wait = new TaskCompletionSource();
        token.Register(() => wait.TrySetCanceled(token));
        _wait = wait;
        return wait.Task;
    }

    private void Elapse() => _wait.TrySetResult();

    [Fact]
    public void 一直失败_隔2_5_10分钟各试一次_然后停止()
    {
        _checks.Finish(success: false);
        Assert.True(_retry.IsPending);

        Elapse();
        Elapse();
        Assert.True(_retry.IsPending);
        Elapse();

        Assert.Equal([2, 5, 10], _minutes);
        Assert.Equal(3, _checks.Calls);
        Assert.False(_retry.IsPending);
    }

    [Fact]
    public void 重试成功_不再重试()
    {
        _checks.Finish(success: false);
        _checks.Succeeds = true;

        Elapse();

        Assert.Equal([2], _minutes);
        Assert.Equal(1, _checks.Calls);
        Assert.False(_retry.IsPending);
    }

    [Fact]
    public void 检查成功_不安排重试()
    {
        _checks.Finish(success: true);

        Assert.Empty(_minutes);
        Assert.False(_retry.IsPending);
    }

    [Fact]
    public void 等待时别处检查成功_取消重试()
    {
        _checks.Finish(success: false);

        _checks.Finish(success: true);
        Elapse();

        Assert.False(_retry.IsPending);
        Assert.Equal(0, _checks.Calls);
    }

    [Fact]
    public void 等待时别处又失败_不重复安排()
    {
        _checks.Finish(success: false);
        _checks.Finish(success: false);

        Assert.Equal([2], _minutes);
    }

    [Fact]
    public void 有资源任务时_只等待_不算次数()
    {
        _busy = true;
        _checks.Finish(success: false);
        Elapse();
        Assert.Equal(0, _checks.Calls);

        _busy = false;
        Elapse();

        Assert.Equal(1, _checks.Calls);
        Assert.Equal([2, 2, 5], _minutes);
    }

    [Fact]
    public void 重试用完后再次失败_重新开始()
    {
        _checks.Finish(success: false);
        Elapse();
        Elapse();
        Elapse();

        _checks.Finish(success: false);

        Assert.True(_retry.IsPending);
        Assert.Equal([2, 5, 10, 2], _minutes);
    }

    [Fact]
    public void 重试用完时_通知界面()
    {
        var pending = new List<bool>();
        _retry.Changed += () => pending.Add(_retry.IsPending);

        _checks.Finish(success: false);
        Elapse();
        Elapse();
        Elapse();

        Assert.Equal([true, true, true, true, false], pending);
    }
}
