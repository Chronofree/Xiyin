using Xiyin.Core.Game;

namespace Xiyin.Core.Windowing;

public enum LifetimeCommand
{
    None,

    AskCloseAction,

    CloseWindow,

    ExitAll,
}

public sealed class AppLifetime(IWindowSettings settings)
{
    private bool _asking;

    public bool IsClosing { get; private set; }

    public LifetimeCommand CloseRequested()
    {
        if (IsClosing || _asking)
        {
            return LifetimeCommand.None;
        }

        var action = settings.GetCloseAction();
        if (action == CloseAction.Ask)
        {
            _asking = true;
            return LifetimeCommand.AskCloseAction;
        }

        return Close(action);
    }

    public LifetimeCommand CloseChosen(CloseAction? choice)
    {
        if (!_asking)
        {
            return LifetimeCommand.None;
        }

        _asking = false;

        if (IsClosing || choice is not { } chosen || chosen == CloseAction.Ask)
        {
            return LifetimeCommand.None;
        }

        settings.SetCloseAction(chosen);
        return Close(chosen);
    }

    public LifetimeCommand ExitRequested()
    {
        if (IsClosing)
        {
            return LifetimeCommand.None;
        }

        _asking = false;
        IsClosing = true;
        return LifetimeCommand.CloseWindow;
    }

    public LifetimeCommand GameChanged(GameEvent change)
    {
        if (IsClosing
            || change.Kind != GameEventKind.Started
            || change.Session is not { LaunchedByXiyin: true })
        {
            return LifetimeCommand.None;
        }

        _asking = false;
        IsClosing = true;
        return LifetimeCommand.CloseWindow;
    }

    private LifetimeCommand Close(CloseAction action)
    {
        IsClosing = true;
        return action == CloseAction.Exit ? LifetimeCommand.ExitAll : LifetimeCommand.CloseWindow;
    }
}