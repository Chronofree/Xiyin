using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Xiyin.Core.Game;
using Xiyin.Core.Windowing;

namespace Xiyin.Services;

public sealed class WindowHost(
    IServiceProvider services,
    AppLifetime lifetime,
    ThemeService themeService,
    BackgroundLink background,
    IGameWatcher gameWatcher)
{
    private DispatcherQueue? _dispatcher;

    public MainWindow? Current { get; private set; }

    public void Start(bool restoring = false)
    {
        var window = services.GetRequiredService<MainWindow>();
        window.CloseRequested += OnCloseRequested;
        Current = window;
        _dispatcher = window.DispatcherQueue;
        gameWatcher.Changed += OnGameChanged;

        themeService.Attach(window);
        window.ApplySavedState();
        window.Activate();

        if (restoring)
        {
            window.BringToFront();
        }
    }

    public void BringToFront() => Current?.BringToFront();

    public void OnExitAll() => Run(lifetime.ExitRequested());

    private void OnCloseRequested(object? sender, EventArgs e) => HandleCloseAsync();

    private void OnGameChanged(object? sender, GameEvent e) => _dispatcher?.TryEnqueue(() => CollapseIfNeeded(e));

    private void CollapseIfNeeded(GameEvent change)
    {
        if (lifetime.GameChanged(change) != LifetimeCommand.CloseWindow)
        {
            return;
        }

        Debug.WriteLine("[汐音·窗口] 游戏已运行，自动收起");
        background.EnsureBackground();
        background.NotifyCollapsed();
        Shutdown();
    }

    private async void HandleCloseAsync()
    {
        var command = lifetime.CloseRequested();
        if (command == LifetimeCommand.AskCloseAction)
        {
            command = await AskCloseActionAsync();
        }

        Run(command);
    }

    private async Task<LifetimeCommand> AskCloseActionAsync()
    {
        if (Current is not { } window)
        {
            return lifetime.CloseChosen(null);
        }

        return lifetime.CloseChosen(await window.AskCloseActionAsync());
    }

    private void Run(LifetimeCommand command)
    {
        switch (command)
        {
            case LifetimeCommand.CloseWindow:
                Shutdown();
                break;

            case LifetimeCommand.ExitAll:
                background.ExitAll();
                Shutdown();
                break;
        }
    }

    private void Shutdown()
    {
        gameWatcher.Changed -= OnGameChanged;
        _dispatcher = null;
        AppInstance.GetCurrent().UnregisterKey();

        if (Current is { } window)
        {
            Current = null;
            window.SavePlacement();
            window.CloseRequested -= OnCloseRequested;
            window.CloseNow();
        }

        Application.Current.Exit();
    }
}