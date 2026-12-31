using Xiyin.Core.Game;
using Xiyin.Core.Logging;

namespace Xiyin.Core.Resource;

// 后台进程用：游戏启动时暂停预下载，退出后继续；用户自己暂停的不动
public sealed class PredownloadAutoPause(
    IGameWatcher watcher,
    IResourceTaskRunner runner,
    IResourceSettings settings,
    PausedTaskStore store) : IDisposable
{
    private const string Category = "资源";

    private bool _saved;

    // 恢复暂停的任务之后调用；先查一次游戏进程，再决定要不要继续
    public Task StartAsync()
    {
        watcher.Changed += OnGameChanged;
        runner.Changed += OnTaskChanged;

        // 任务不能在调用方的线程上继续，否则退出时等不到它停下
        return Task.Run(() => Guard(() =>
        {
            watcher.RefreshNow();
            Apply();
        }));
    }

    public void Dispose()
    {
        watcher.Changed -= OnGameChanged;
        runner.Changed -= OnTaskChanged;
    }

    // 只在游戏启动时暂停一次，这一局里用户手动开始或继续的不再暂停
    private void OnGameChanged(object? sender, GameEvent e) => Guard(() =>
    {
        if (e.Kind != GameEventKind.Started)
        {
            Apply();
        }
        else if (runner.Current is { Operation: ResourceOperation.Predownload, Status: ResourceTaskStatus.Running }
            && settings.PausePredownloadInGame)
        {
            Log.Info(Category, "游戏已启动，自动暂停预下载");
            runner.Pause(byGame: true);
        }
    });

    private void OnTaskChanged() => Guard(Apply);

    private void Apply()
    {
        var progress = runner.Current;
        if (progress is not { PausedByGame: true })
        {
            if (_saved)
            {
                _saved = false;
                store.Save(null);
            }

            return;
        }

        if (watcher.State == GameRunState.NotRunning)
        {
            Log.Info(Category, "游戏未在运行，自动继续预下载");
            runner.Resume();
            return;
        }

        // 立即保存，直接关机后也能恢复
        _saved = true;
        store.Save(progress);
    }

    // 事件里的异常会影响任务和其他订阅者
    private static void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.Warning(Category, "自动暂停或继续预下载时出错", e);
        }
    }
}
