using Xiyin.Core.Game;
using Xiyin.Core.Lifecycle;

namespace Xiyin.Tests.Lifecycle;

public sealed class RestorePlanTests
{
    [Fact]
    public void 没有收起过_游戏退出不恢复()
    {
        var plan = new RestorePlan();

        Assert.False(plan.ShouldRestore(Event(GameEventKind.Stopped)));
    }

    [Fact]
    public void 收起时游戏在运行_记下待恢复_不立即恢复()
    {
        var plan = new RestorePlan();

        Assert.False(plan.Collapsed(gameRunning: true));
        Assert.True(plan.IsPending);
    }

    [Fact]
    public void 收起时游戏已经不在运行_立即恢复_不留待恢复()
    {
        var plan = new RestorePlan();

        Assert.True(plan.Collapsed(gameRunning: false));
        Assert.False(plan.IsPending);
        Assert.False(plan.ShouldRestore(Event(GameEventKind.Stopped)));
    }

    [Fact]
    public void 收起后游戏退出_恢复一次()
    {
        var plan = new RestorePlan();
        plan.Collapsed(gameRunning: true);

        Assert.True(plan.ShouldRestore(Event(GameEventKind.Stopped)));
        Assert.False(plan.IsPending);
        Assert.False(plan.ShouldRestore(Event(GameEventKind.Stopped)));
    }

    [Theory]
    [InlineData(GameEventKind.LaunchBegan)]
    [InlineData(GameEventKind.Started)]
    [InlineData(GameEventKind.Restarted)]
    [InlineData(GameEventKind.LaunchTimedOut)]
    public void 退出以外的事件_不恢复_保留待恢复(GameEventKind kind)
    {
        var plan = new RestorePlan();
        plan.Collapsed(gameRunning: true);

        Assert.False(plan.ShouldRestore(Event(kind)));
        Assert.True(plan.IsPending);
    }

    [Fact]
    public void 不是由汐音启动的会话退出_也按待恢复处理()
    {
        var plan = new RestorePlan();
        plan.Collapsed(gameRunning: true);

        Assert.True(plan.ShouldRestore(Event(GameEventKind.Stopped, byXiyin: false)));
    }

    private static GameEvent Event(GameEventKind kind, bool byXiyin = true)
    {
        var time = DateTimeOffset.FromUnixTimeSeconds(1_794_800_000);
        var session = new GameSession(1234, time, time, false, byXiyin);
        return new GameEvent(kind, session, time);
    }
}