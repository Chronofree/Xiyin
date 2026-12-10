using Xiyin.Core.Game;
using Xiyin.Core.Windowing;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Windowing;

public sealed class AppLifetimeTests
{
    [Fact]
    public void 启动时不在关闭中()
    {
        Assert.False(Create().Lifetime.IsClosing);
    }

    [Fact]
    public void 没选择过_点关闭时询问_不进入关闭()
    {
        var (lifetime, _) = Create();

        Assert.Equal(LifetimeCommand.AskCloseAction, lifetime.CloseRequested());
        Assert.False(lifetime.IsClosing);
    }

    [Fact]
    public void 询问还没回答时再点关闭_不重复询问()
    {
        var (lifetime, _) = Create();
        lifetime.CloseRequested();

        Assert.Equal(LifetimeCommand.None, lifetime.CloseRequested());
    }

    [Fact]
    public void 询问时选后台继续运行_保存选择并只关闭界面()
    {
        var (lifetime, settings) = Create();
        lifetime.CloseRequested();

        Assert.Equal(LifetimeCommand.CloseWindow, lifetime.CloseChosen(CloseAction.Tray));
        Assert.True(lifetime.IsClosing);
        Assert.Equal(CloseAction.Tray, settings.GetCloseAction());
    }

    [Fact]
    public void 询问时选退出_保存选择并全部退出()
    {
        var (lifetime, settings) = Create();
        lifetime.CloseRequested();

        Assert.Equal(LifetimeCommand.ExitAll, lifetime.CloseChosen(CloseAction.Exit));
        Assert.True(lifetime.IsClosing);
        Assert.Equal(CloseAction.Exit, settings.GetCloseAction());
    }

    [Fact]
    public void 取消询问_不关闭_下次关闭还会询问()
    {
        var (lifetime, settings) = Create();
        lifetime.CloseRequested();

        Assert.Equal(LifetimeCommand.None, lifetime.CloseChosen(null));
        Assert.False(lifetime.IsClosing);
        Assert.Equal(CloseAction.Ask, settings.GetCloseAction());
        Assert.Equal(LifetimeCommand.AskCloseAction, lifetime.CloseRequested());
    }

    [Fact]
    public void 没有询问时收到回答_忽略()
    {
        var (lifetime, settings) = Create();

        Assert.Equal(LifetimeCommand.None, lifetime.CloseChosen(CloseAction.Exit));
        Assert.False(lifetime.IsClosing);
        Assert.Equal(CloseAction.Ask, settings.GetCloseAction());
    }

    [Fact]
    public void 已选后台继续运行_点关闭只关闭界面_不询问()
    {
        var (lifetime, _) = Create(CloseAction.Tray);

        Assert.Equal(LifetimeCommand.CloseWindow, lifetime.CloseRequested());
    }

    [Fact]
    public void 已选退出_点关闭全部退出()
    {
        var (lifetime, _) = Create(CloseAction.Exit);

        Assert.Equal(LifetimeCommand.ExitAll, lifetime.CloseRequested());
    }

    [Fact]
    public void 收到全部退出_只关闭界面_不再转发()
    {
        var (lifetime, _) = Create(CloseAction.Exit);

        Assert.Equal(LifetimeCommand.CloseWindow, lifetime.ExitRequested());
        Assert.True(lifetime.IsClosing);
    }

    [Fact]
    public void 询问时收到全部退出_之后的回答不再生效()
    {
        var (lifetime, settings) = Create();
        lifetime.CloseRequested();

        Assert.Equal(LifetimeCommand.CloseWindow, lifetime.ExitRequested());
        Assert.Equal(LifetimeCommand.None, lifetime.CloseChosen(CloseAction.Tray));
        Assert.Equal(CloseAction.Ask, settings.GetCloseAction());
    }

    [Fact]
    public void 关闭中_其他请求都不做任何事()
    {
        var (lifetime, _) = Create(CloseAction.Exit);
        lifetime.CloseRequested();

        Assert.Equal(LifetimeCommand.None, lifetime.CloseRequested());
        Assert.Equal(LifetimeCommand.None, lifetime.ExitRequested());
    }

    [Fact]
    public void 由汐音启动的游戏开始运行_收起界面()
    {
        var (lifetime, _) = Create(CloseAction.Tray);

        Assert.Equal(LifetimeCommand.CloseWindow, lifetime.GameChanged(Event(GameEventKind.Started, byXiyin: true)));
        Assert.True(lifetime.IsClosing);
    }

    [Fact]
    public void 已选退出_收起也只关闭界面()
    {
        var (lifetime, _) = Create(CloseAction.Exit);

        Assert.Equal(LifetimeCommand.CloseWindow, lifetime.GameChanged(Event(GameEventKind.Started, byXiyin: true)));
    }

    [Fact]
    public void 没选择过_收起不询问_不保存选择()
    {
        var (lifetime, settings) = Create();

        Assert.Equal(LifetimeCommand.CloseWindow, lifetime.GameChanged(Event(GameEventKind.Started, byXiyin: true)));
        Assert.Equal(CloseAction.Ask, settings.GetCloseAction());
    }

    [Fact]
    public void 不是由汐音启动的游戏_不收起()
    {
        var (lifetime, _) = Create(CloseAction.Tray);

        Assert.Equal(LifetimeCommand.None, lifetime.GameChanged(Event(GameEventKind.Started, byXiyin: false)));
        Assert.Equal(LifetimeCommand.None, lifetime.GameChanged(Event(GameEventKind.Started, byXiyin: false, foundAtStartup: true)));
        Assert.False(lifetime.IsClosing);
    }

    [Theory]
    [InlineData(GameEventKind.LaunchBegan)]
    [InlineData(GameEventKind.Stopped)]
    [InlineData(GameEventKind.LaunchTimedOut)]
    public void 开始运行以外的事件_不收起(GameEventKind kind)
    {
        var (lifetime, _) = Create(CloseAction.Tray);

        Assert.Equal(LifetimeCommand.None, lifetime.GameChanged(Event(kind, byXiyin: true)));
        Assert.False(lifetime.IsClosing);
    }

    [Fact]
    public void 没有会话的开始事件_不收起()
    {
        var (lifetime, _) = Create(CloseAction.Tray);
        var change = new GameEvent(GameEventKind.Started, null, DateTimeOffset.UnixEpoch);

        Assert.Equal(LifetimeCommand.None, lifetime.GameChanged(change));
    }

    [Fact]
    public void 询问时游戏开始运行_收起_之后的回答不再生效()
    {
        var (lifetime, settings) = Create();
        lifetime.CloseRequested();

        Assert.Equal(LifetimeCommand.CloseWindow, lifetime.GameChanged(Event(GameEventKind.Started, byXiyin: true)));
        Assert.Equal(LifetimeCommand.None, lifetime.CloseChosen(CloseAction.Exit));
        Assert.Equal(CloseAction.Ask, settings.GetCloseAction());
    }

    [Fact]
    public void 关闭中_不收起()
    {
        var (lifetime, _) = Create(CloseAction.Tray);
        lifetime.CloseRequested();

        Assert.Equal(LifetimeCommand.None, lifetime.GameChanged(Event(GameEventKind.Started, byXiyin: true)));
    }

    [Fact]
    public void 收起后_点关闭和全部退出都不做任何事()
    {
        var (lifetime, _) = Create(CloseAction.Exit);
        lifetime.GameChanged(Event(GameEventKind.Started, byXiyin: true));

        Assert.Equal(LifetimeCommand.None, lifetime.CloseRequested());
        Assert.Equal(LifetimeCommand.None, lifetime.ExitRequested());
    }

    private static GameEvent Event(GameEventKind kind, bool byXiyin, bool foundAtStartup = false)
    {
        var time = DateTimeOffset.FromUnixTimeSeconds(1_794_800_000);
        var session = new GameSession(1234, time, time, foundAtStartup, byXiyin);
        return new GameEvent(kind, session, time);
    }

    private static (AppLifetime Lifetime, IWindowSettings Settings) Create(CloseAction? saved = null)
    {
        var settings = new WindowSettings(new InMemorySettingStore());
        if (saved is { } action)
        {
            settings.SetCloseAction(action);
        }

        return (new AppLifetime(settings), settings);
    }
}