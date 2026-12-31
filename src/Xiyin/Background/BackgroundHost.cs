using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Xiyin.Core;
using Xiyin.Core.Community;
using Xiyin.Core.Gacha;
using Xiyin.Core.Game;
using Xiyin.Core.Lifecycle;
using Xiyin.Core.Logging;
using Xiyin.Core.PlayTime;
using Xiyin.Core.Resource;
using Xiyin.Core.Storage;

namespace Xiyin.Background;

public static class BackgroundHost
{
    private static readonly TimeSpan SignStartupDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SignResumeDelay = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan TrayTipInterval = TimeSpan.FromSeconds(1);

    // 资源任务停止后等这么久，再整理一次内存
    private static readonly TimeSpan ResourceReleaseDelay = TimeSpan.FromSeconds(10);

    // 启动后过一会儿检查一次缓存和数据库备份，之后每小时看一次有没有到时间
    private static readonly TimeSpan MaintenanceDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MaintenanceInterval = TimeSpan.FromHours(1);

    // 退出时等任务暂停的最长时间
    private static readonly TimeSpan ResourcePauseWait = TimeSpan.FromSeconds(15);

    public static int Run()
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        using var services = new ServiceCollection()
            .AddXiyinCore(PlayTimeMode.Record)
            .BuildServiceProvider();
        var names = services.GetRequiredService<LifecycleNames>();

        using var presence = ProcessPresence.TryClaim(names.Background);
        if (presence is null)
        {
            return 0;
        }

        Log.Start(services.GetRequiredService<DataPaths>().LogDirectory, LogRoles.Background, GachaTransfer.EntryVersion());

        // 由主界面提示和恢复，免得两边同时替换文件
        if (services.GetRequiredService<IDatabaseRecovery>().IsDamaged())
        {
            Log.Error("后台", "数据库已损坏，退出");
            Log.Shutdown();
            return 1;
        }

        var controller = DispatcherQueueController.CreateOnCurrentThread();
        var queue = controller.DispatcherQueue;
        SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(queue));

        var watcher = services.GetRequiredService<IGameWatcher>();
        var playTime = services.GetRequiredService<IPlayTimeService>();
        playTime.Start();
        watcher.Start();

        using var exit = NamedSignal.Broadcast(names.Exit);
        exit.Reset();
        exit.Listen(() => queue.TryEnqueue(() => queue.EnqueueEventLoopExit()));

        using var launchBegan = NamedSignal.Pulse(names.LaunchBegan);
        launchBegan.Listen(() => watcher.BeginLaunch());

        var restore = new RestorePlan();
        watcher.Changed += (_, e) => queue.TryEnqueue(() =>
        {
            if (restore.ShouldRestore(e))
            {
                Log.Info("后台", "游戏已退出，恢复窗口");
                OpenWindow(restore: true);
            }
        });

        using var collapsed = NamedSignal.Pulse(names.Collapsed);
        collapsed.Listen(() =>
        {
            watcher.RefreshNow();
            queue.TryEnqueue(() =>
            {
                if (restore.Collapsed(watcher.State == GameRunState.Running))
                {
                    Log.Info("后台", "收起时游戏已不在运行，立即恢复");
                    OpenWindow(restore: true);
                }
            });
        });

        using var tray = new TrayIcon();
        tray.OpenRequested += (_, _) => OpenWindow();
        tray.ExitRequested += (_, _) => exit.Set();

        var signs = services.GetRequiredService<SignCoordinator>();
        var signTimer = queue.CreateTimer();
        signTimer.Interval = TimeSpan.FromMinutes(1);
        signTimer.Tick += (_, _) => RunSign(() => signs.TickAsync());
        tray.Resumed += (_, _) =>
        {
            signTimer.Stop();
            RunSign(async () =>
            {
                try
                {
                    await Task.Delay(SignResumeDelay);
                    await signs.CatchUpAsync();
                }
                finally
                {
                    signTimer.Start();
                }
            });
        };
        RunSign(async () =>
        {
            await Task.Delay(SignStartupDelay);
            await signs.CatchUpAsync();
        });
        signTimer.Start();

        var resources = services.GetRequiredService<IResourceTaskRunner>();
        var resourceServer = services.GetRequiredService<ResourceTaskServer>();
        var tipTimer = queue.CreateTimer();
        tipTimer.Interval = TrayTipInterval;
        var releaseTimer = queue.CreateTimer();
        releaseTimer.Interval = ResourceReleaseDelay;
        releaseTimer.IsRepeating = false;
        var wasRunning = false;
        void UpdateTip()
        {
            var progress = resources.Current;
            tray.SetToolTip(ResourceProgressText.TrayTip(progress));
            var running = progress?.Status == ResourceTaskStatus.Running;
            if (running)
            {
                tipTimer.Start();
                releaseTimer.Stop();
            }
            else
            {
                tipTimer.Stop();
                if (wasRunning)
                {
                    releaseTimer.Start();
                }
            }

            wasRunning = running;
        }

        tipTimer.Tick += (_, _) => UpdateTip();
        releaseTimer.Tick += (_, _) => ReleaseMemory();
        resources.Changed += () => queue.TryEnqueue(UpdateTip);
        RestorePausedTask(services, resources);
        var discarder = services.GetRequiredService<DownloadDiscarder>();
        discarder.Start();
        var autoPause = services.GetRequiredService<PredownloadAutoPause>();
        _ = autoPause.StartAsync();
        resourceServer.Start();

        var cacheCleaner = services.GetRequiredService<ICacheAutoCleaner>();
        var backup = services.GetRequiredService<IDatabaseBackup>();
        var maintenanceTimer = queue.CreateTimer();
        maintenanceTimer.Interval = MaintenanceDelay;
        maintenanceTimer.Tick += (_, _) =>
        {
            maintenanceTimer.Interval = MaintenanceInterval;
            _ = Task.Run(() =>
            {
                CleanCache(cacheCleaner);
                backup.RunIfDue();
            });
        };
        maintenanceTimer.Start();

        Log.Info("后台", "已启动");
        queue.RunEventLoop();

        maintenanceTimer.Stop();
        tipTimer.Stop();
        releaseTimer.Stop();
        resourceServer.Dispose();
        autoPause.Dispose();
        StopResourceTask(resources);
        discarder.DeleteOnExit();
        services.GetRequiredService<PausedTaskStore>().Save(resources.Current);
        signTimer.Stop();
        playTime.SaveCurrent();
        Log.Info("后台", "已退出");
        Log.Shutdown();
        return 0;
    }

    // 托盘静置时没有新的分配，垃圾回收不会自己运行；任务结束后主动回收一次，把下载缓冲等占用还给系统
    private static void ReleaseMemory()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        Log.Info("资源", "任务结束，已整理内存");
    }

    // 退出前暂停任务，下次继续时已完成的部分不重做
    private static void StopResourceTask(IResourceTaskRunner resources)
    {
        if (resources.Current?.Status != ResourceTaskStatus.Running)
        {
            return;
        }

        resources.Pause();
        if (!resources.WaitAsync().Wait(ResourcePauseWait))
        {
            Log.Warning("资源", "退出时任务没能及时暂停");
        }
    }

    // 上次退出时暂停着的任务，恢复成“已暂停”，点继续时重新执行；因游戏暂停的由 PredownloadAutoPause 继续
    private static void RestorePausedTask(IServiceProvider services, IResourceTaskRunner resources)
    {
        var store = services.GetRequiredService<PausedTaskStore>();
        var installs = services.GetRequiredService<IGameInstallStore>();
        installs.Sync();
        if (store.Take() is not { } task
            || !task.IsCurrent(installs.Get(), services.GetRequiredService<StagedDownloads>()))
        {
            return;
        }

        var job = services.GetRequiredService<ResourceJobFactory>().Create(task.Operation, task.TargetVersion);
        resources.Restore(job, task.Stage, task.DoneBytes, task.TotalBytes, task.ByGame);
        Log.Info("资源", $"已恢复上次暂停的 {task.Operation} {task.TargetVersion}".TrimEnd());
    }

    private static void CleanCache(ICacheAutoCleaner cleaner)
    {
        try
        {
            cleaner.RunIfDue();
        }
        catch (Exception e)
        {
            Log.Warning("缓存", "自动清理出错", e);
        }
    }

    private static async void RunSign(Func<Task> run)
    {
        try
        {
            await run();
        }
        catch (Exception e)
        {
            Log.Warning("签到", "出错", e);
        }
    }

    public static void OpenWindow(bool restore = false)
    {
        if (Environment.ProcessPath is not { } exe)
        {
            return;
        }

        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            WorkingDirectory = AppContext.BaseDirectory,
        };
        if (restore)
        {
            start.ArgumentList.Add(ProcessRoles.RestoreArgument);
        }

        Process.Start(start);
    }
}