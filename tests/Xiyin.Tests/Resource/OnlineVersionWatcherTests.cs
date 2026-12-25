using Xiyin.Core.Resource;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class OnlineVersionWatcherTests
{
    private readonly FakeResourceCheckService _checks = new();
    private int _changes;

    private void Watch() => new OnlineVersionWatcher(_checks).Changed += () => _changes++;

    private static ResourceCheckResult Result(ResourceCheckState state, string? local, string? target = null) =>
        new(state, DateTimeOffset.UnixEpoch, "UHD", local, target);

    [Fact]
    public void 开放新版本_通知一次()
    {
        _checks.Last = Result(ResourceCheckState.UpToDate, "4.0.0", "4.0.0");
        Watch();

        _checks.Finish(Result(ResourceCheckState.UpdateAvailable, "4.0.0", "4.1.0"));
        _checks.Finish(Result(ResourceCheckState.UpdateAvailable, "4.0.0", "4.1.0"));
        _checks.Finish(Result(ResourceCheckState.UpToDate, "4.1.0", "4.1.0"));

        Assert.Equal(1, _changes);
    }

    [Fact]
    public void 可以预下载_还没开放_不通知()
    {
        _checks.Last = Result(ResourceCheckState.UpToDate, "4.0.0", "4.0.0");
        Watch();

        _checks.Finish(Result(ResourceCheckState.PredownloadAvailable, "4.0.0", "4.1.0"));
        Assert.Equal(0, _changes);

        _checks.Finish(Result(ResourceCheckState.UpdateAvailable, "4.0.0", "4.1.0"));
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void 没有结果或结果太旧_第一次检查只作为起点()
    {
        _checks.Last = Result(ResourceCheckState.UpToDate, "4.0.0", "4.0.0");
        _checks.Stale = true;
        Watch();

        _checks.Finish(Result(ResourceCheckState.UpdateAvailable, "4.0.0", "4.1.0"));
        Assert.Equal(0, _changes);

        _checks.Finish(Result(ResourceCheckState.UpdateAvailable, "4.0.0", "4.2.0"));
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void 检查失败或找不到游戏_不通知_也不影响之后的比较()
    {
        _checks.Last = Result(ResourceCheckState.UpToDate, "4.0.0", "4.0.0");
        Watch();

        _checks.Finish(success: false);
        _checks.Finish(Result(ResourceCheckState.GameNotFound, null));
        Assert.Equal(0, _changes);

        _checks.Finish(Result(ResourceCheckState.UpdateAvailable, "4.0.0", "4.1.0"));
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void 换成版本更旧的游戏目录_不通知()
    {
        _checks.Last = Result(ResourceCheckState.UpToDate, "4.1.0", "4.1.0");
        Watch();

        _checks.Finish(Result(ResourceCheckState.UpToDate, "4.0.0", "4.0.0"));

        Assert.Equal(0, _changes);
    }
}
