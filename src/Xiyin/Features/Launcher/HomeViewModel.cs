using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Xiyin.Core.Activity;
using Xiyin.Core.Community;
using Xiyin.Core.Game;
using Xiyin.Core.Home;
using Xiyin.Core.PlayTime;
using Xiyin.Core.Redeem;
using Xiyin.Core.Resource;
using Xiyin.Core.Todo;
using Xiyin.Services;

namespace Xiyin.Features.Launcher;

// 游戏状态、信息卡、时长、视频按钮和启动；资源入口、社区数据、待办和兑换码在同名的其他文件里
public sealed partial class HomeViewModel(
    IGameLauncher launcher,
    IGameLocator locator,
    IGameWatcher watcher,
    IPlayTimeService playTime,
    IGameInstallStore installs,
    IHomeSettings homeSettings,
    IFolderPicker folderPicker,
    WallpaperService wallpaperService,
    BackgroundLink background,
    ICommunityAccountStore communityAccounts,
    ICommunityDataService communityData,
    IGameDataRefresher refresher,
    IHomeNotices homeNotices,
    IActivityService activities,
    ITodoService todos,
    IRedeemService redeem,
    ResourceTaskMonitor resources,
    IResourceCheckService checks,
    ResourceCheckRetry checkRetry,
    IOfficialLauncherMonitor officialLauncher,
    TimeProvider time) : ObservableObject
{
    private const string Unknown = "—";

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(1);

    private DispatcherQueue? _dispatcher;

    private DispatcherQueueTimer? _refreshTimer;

    private bool _isCallingLaunch;

    public event EventHandler<Notice>? NoticeRaised;

    // 没找到游戏时点了主按钮：页面弹出“安装游戏 / 选择已安装的游戏”
    public event EventHandler? GameMissing;

    // ===== 游戏状态 =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(StartGlyph), nameof(GameStateName))]
    [NotifyCanExecuteChangedFor(nameof(PrimaryActionCommand), nameof(OpenGameDirectoryCommand), nameof(ReimportGameInfoCommand))]
    public partial bool IsGameFound { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(StartGlyph), nameof(GameStateName))]
    [NotifyCanExecuteChangedFor(nameof(PrimaryActionCommand))]
    public partial bool IsGameRunning { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText), nameof(StartGlyph), nameof(GameStateName))]
    [NotifyCanExecuteChangedFor(nameof(PrimaryActionCommand))]
    public partial bool IsBusy { get; set; }

    // 正在更新或修复游戏文件，不能启动
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText))]
    [NotifyCanExecuteChangedFor(nameof(PrimaryActionCommand))]
    public partial bool IsResourceBlocking { get; set; }

    public string ButtonText =>
        IsGameRunning ? "游戏运行中"
        : IsBusy ? "正在启动"
        : IsResourceBlocking ? resources.Current?.Operation switch
        {
            ResourceOperation.Repair => "正在修复",
            ResourceOperation.Install => "正在安装",
            _ => "正在更新",
        }
        : IsGameFound ? StartText
        : "选择游戏目录";

    public string StartGlyph =>
        IsGameRunning ? "\uE73E"
        : !IsGameFound ? "\uE8B7"
        : StartMode == HomeStartMode.Update ? "\uE896"
        : "\uF5B0";

    public string GameStateName =>
        IsGameRunning ? "Running"
        : IsBusy ? "Launching"
        : "Idle";

    // ===== 信息卡 =====

    [ObservableProperty]
    public partial bool ShowInfoCard { get; set; } = true;

    [ObservableProperty]
    public partial string GameVersion { get; set; } = Unknown;

    private void RefreshInfo()
    {
        ShowInfoCard = homeSettings.GetShowInfoCard();

        var info = installs.Get();
        var bundle = info is null ? null : ResourceBundles.ChooseDefault(info.Bundles, launcher.GetOptions().PreferredBundle);
        GameVersion = bundle?.Version ?? Unknown;
    }

    [RelayCommand(CanExecute = nameof(IsGameFound))]
    private void OpenGameDirectory()
    {
        if (locator.Locate() is { } directory)
        {
            Process.Start(new ProcessStartInfo { FileName = directory, UseShellExecute = true })?.Dispose();
        }
    }

    [RelayCommand(CanExecute = nameof(IsGameFound))]
    private void ReimportGameInfo()
    {
        var info = installs.Reimport();
        Notify(LaunchMessages.Reimported(info, launcher.GetOptions().PreferredBundle));
        RefreshInfo();
    }

    [RelayCommand]
    private void HideInfoCard()
    {
        ShowInfoCard = false;
        homeSettings.SetShowInfoCard(false);
        Notify(new Notice(NoticeKind.Info, "已隐藏信息卡", "可以在设置中重新打开。"));
    }

    // ===== 时长 =====

    [ObservableProperty]
    public partial string TodayText { get; set; } = PlayTimeText.NoRecord;

    private void RefreshPlayTime()
    {
        var summary = playTime.GetSummary();
        TodayText = PlayTimeText.Short(summary, summary.Today);
    }

    // ===== 视频壁纸按钮 =====

    [ObservableProperty]
    public partial bool HasVideo { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VideoButtonGlyph))]
    [NotifyPropertyChangedFor(nameof(VideoButtonToolTip))]
    public partial bool IsVideoPaused { get; set; }

    public string VideoButtonGlyph => IsVideoPaused ? "\uE768" : "\uE769";

    public string VideoButtonToolTip => IsVideoPaused ? "继续播放壁纸" : "暂停壁纸";

    [RelayCommand]
    private void ToggleVideoPause()
    {
        wallpaperService.SetManuallyPaused(!IsVideoPaused);
        RefreshVideo();
    }

    private void RefreshVideo()
    {
        HasVideo = wallpaperService.CurrentVideoPath is not null;
        IsVideoPaused = wallpaperService.IsManuallyPaused;
    }

    // ===== 页面进入与离开 =====

    public void Activate()
    {
        if (_dispatcher is not null)
        {
            return;
        }

        _dispatcher = DispatcherQueue.GetForCurrentThread();
        watcher.Changed += OnGameChanged;
        playTime.Changed += OnPlayTimeChanged;
        wallpaperService.VideoChanged += OnVideoChanged;
        wallpaperService.ManualPauseChanged += OnManualPauseChanged;
        refresher.Changed += OnRefreshChanged;
        resources.Changed += OnResourceChanged;
        resources.NoticePending += OnResourceNotice;
        checkRetry.Changed += OnCheckCompleted;
        _refreshTimer = _dispatcher.CreateTimer();
        _refreshTimer.Interval = RefreshInterval;
        _refreshTimer.Tick += OnRefreshTick;
        _refreshTimer.Start();

        IsGameFound = locator.Locate() is not null;
        RefreshInfo();
        ApplyGameState();
        RefreshPlayTime();
        RefreshVideo();
        ApplyResource();
        _ = LoadCommunityAsync(refreshIfStale: true);
        _ = RefreshTodosAsync();
        _ = RefreshActivitiesAsync();
        _ = RefreshResourceEntryAsync();
        _ = CheckResourcesIfStaleAsync();

        // 资源任务的提示优先，其他提示等下次
        if (resources.TakeNotice() is { } notice)
        {
            ResourceNoticeRaised?.Invoke(this, notice);
        }
        else
        {
            _ = CheckRemindersAsync(homeNotices.OnEnter);
        }
    }

    public void Deactivate()
    {
        watcher.Changed -= OnGameChanged;
        playTime.Changed -= OnPlayTimeChanged;
        wallpaperService.VideoChanged -= OnVideoChanged;
        wallpaperService.ManualPauseChanged -= OnManualPauseChanged;
        refresher.Changed -= OnRefreshChanged;
        resources.Changed -= OnResourceChanged;
        resources.NoticePending -= OnResourceNotice;
        checkRetry.Changed -= OnCheckCompleted;
        _refreshTimer?.Stop();
        _refreshTimer = null;
        _dispatcher = null;
    }

    private void OnGameChanged(object? sender, GameEvent e) => _dispatcher?.TryEnqueue(() =>
    {
        ApplyGameState();
        if (e.Kind == GameEventKind.LaunchTimedOut)
        {
            Notify(LaunchMessages.LaunchTimedOut());
        }
    });

    private void OnPlayTimeChanged(object? sender, EventArgs e) => _dispatcher?.TryEnqueue(RefreshPlayTime);

    // 停在主页时每分钟一次：更新体力推算和待办的剩余时间，看要不要检查兑换码、游戏是否在别处更新过
    private void OnRefreshTick(DispatcherQueueTimer sender, object args)
    {
        ApplyCommunity();
        _ = RefreshTodosAsync();
        _ = RefreshRedeemAsync();
        _ = SyncGameInfoAsync();
    }

    private void OnVideoChanged(object? sender, string? path) => RefreshVideo();

    private void OnManualPauseChanged(object? sender, EventArgs e) => RefreshVideo();

    // ===== 游戏状态与启动 =====

    private void ApplyGameState()
    {
        var state = watcher.State;
        IsGameRunning = state == GameRunState.Running;
        IsBusy = _isCallingLaunch || state == GameRunState.Launching;

        if (!IsGameFound && IsGameRunning)
        {
            IsGameFound = locator.Locate() is not null;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunPrimaryAction))]
    private async Task PrimaryActionAsync()
    {
        if (!IsGameFound)
        {
            GameMissing?.Invoke(this, EventArgs.Empty);
            return;
        }

        // 有新版本时这个按钮是“更新游戏 / 继续更新”
        if (StartMode != HomeStartMode.Launch && _resourceView is { } view)
        {
            var environment = await ReadEnvironmentAsync();
            await RunResourceDecisionAsync(HomeResourcePlanner.OnStart(view, checks.Last, _staging, environment), environment.FreeBytes);
            return;
        }

        _isCallingLaunch = true;
        ApplyGameState();
        try
        {
            // 暂停或出错的更新、修复会继续改游戏文件，启动前先取消
            if (resources.Current is { Status: not ResourceTaskStatus.Running, Operation: not ResourceOperation.Predownload })
            {
                await resources.CancelAsync();
            }

            if (!await Task.Run(watcher.BeginLaunch))
            {
                Notify(LaunchMessages.For(new LaunchOutcome(GameLaunchResult.AlreadyRunning)));
                return;
            }

            background.NotifyLaunchBegan();

            var outcome = await Task.Run(launcher.Launch);
            Notify(LaunchMessages.For(outcome));
            if (outcome.Result == GameLaunchResult.Started)
            {
                await Task.Run(watcher.RefreshNow);
            }
            else
            {
                watcher.CancelLaunch();
            }
        }
        finally
        {
            _isCallingLaunch = false;
            ApplyGameState();
        }
    }

    private bool CanRunPrimaryAction() => !IsBusy && !IsGameRunning && !IsResourceBlocking;

    public async Task ChooseGameDirectoryAsync()
    {
        var selected = await folderPicker.PickFolderAsync();
        if (selected is null)
        {
            return;
        }

        Notify(locator.SetFromUserSelection(selected) is { } directory
            ? LaunchMessages.DirectoryFound(directory)
            : LaunchMessages.DirectoryInvalid());

        IsGameFound = locator.Locate() is not null;
        RefreshInfo();
    }

    private void Notify(Notice notice) => NoticeRaised?.Invoke(this, notice);
}
