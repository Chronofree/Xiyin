using System.Diagnostics;
using Xiyin.Core.Lifecycle;

namespace Xiyin.Services;

public sealed class BackgroundLink : IDisposable
{
    private readonly LifecycleNames _names;
    private readonly NamedSignal _exit;
    private readonly NamedSignal _launchBegan;
    private readonly NamedSignal _collapsed;

    public BackgroundLink(LifecycleNames names)
    {
        _names = names;
        _exit = NamedSignal.Broadcast(names.Exit);
        _launchBegan = NamedSignal.Pulse(names.LaunchBegan);
        _collapsed = NamedSignal.Pulse(names.Collapsed);
    }

    public void EnsureBackground()
    {
        if (ProcessPresence.Exists(_names.Background) || Environment.ProcessPath is not { } exe)
        {
            return;
        }

        _exit.Reset();
        Process.Start(new ProcessStartInfo(exe, ProcessRoles.BackgroundArgument)
        {
            UseShellExecute = false,
            WorkingDirectory = AppContext.BaseDirectory,
        });
    }

    public void OnExitAll(Action callback) => _exit.Listen(callback);

    public void ExitAll() => _exit.Set();

    // 让后台退出并等它结束；本来就没有运行也返回 true
    public bool StopBackground(TimeSpan timeout)
    {
        if (!ProcessPresence.Exists(_names.Background))
        {
            return true;
        }

        _exit.Set();
        return SpinWait.SpinUntil(() => !ProcessPresence.Exists(_names.Background), timeout);
    }

    public void NotifyLaunchBegan() => _launchBegan.Set();

    public void NotifyCollapsed() => _collapsed.Set();

    public void Dispose()
    {
        _exit.Dispose();
        _launchBegan.Dispose();
        _collapsed.Dispose();
    }
}