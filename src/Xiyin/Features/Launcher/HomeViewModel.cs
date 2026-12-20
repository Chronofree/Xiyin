using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Xiyin.Core.Community;
using Xiyin.Core.Game;
using Xiyin.Core.Home;
using Xiyin.Core.PlayTime;
using Xiyin.Core.Resource;
using Xiyin.Services;
using Xiyin.Shell;

namespace Xiyin.Features.Launcher;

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
    ISignSettings signSettings,
    ITowerReminderService towerReminder,
    ResourceTaskMonitor resources,
    IResourceCheckService checks,
    IOfficialLauncherMonitor officialLauncher,
    TimeProvider time) : ObservableObject
{
    private const string Unknown = "—";

    private DispatcherQueue? _dispatcher;

    private bool _isCallingLaunch;

    private CommunityAccount? _mainAccount;

    private GameDataSnapshot? _mainSnapshot;

    // 这次进入主页已经弹过签到失败提示
    private bool _signNoticeShown;

    public event EventHandler<Notice>? NoticeRaised;

    // 自动签到失败、深塔快结束的提示：点击跳到账号信息页
    public event EventHandler<Notice>? SignNoticeRaised;

    // 资源任务完成或出错的提示：点击跳到资源管理页
    public event EventHandler<Notice>? ResourceNoticeRaised;

    // 没找到游戏时点了主按钮：页面弹出“安装游戏 / 选择已安装的游戏”
    public event EventHandler? GameMissing;

    // 页面设置：预下载、更新前弹出全量 / 精简选择框，取消时返回 null
    public Func<ResourceOperation, ResourceCheckResult, long?, Task<ResourceMode?>>? ChooseMode { get; set; }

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

    // ===== 资源任务 =====

    private static readonly Notice StartFailed = new(NoticeKind.Warning, "没能开始任务", "已有任务在进行，或后台进程没有响应。");

    private HomeResourceView? _resourceView;
    private ResourceStaging _staging = ResourceStaging.None;
    private int _resourceVersion;

    // “开始游戏”按钮的模式：开始游戏 / 更新游戏 / 继续更新
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartGlyph))]
    public partial HomeStartMode StartMode { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText))]
    public partial string StartText { get; set; } = HomeResourcePlanner.LaunchText;

    // 空字符串时不显示悬停提示
    [ObservableProperty]
    public partial string? StartToolTip { get; set; }

    [ObservableProperty]
    public partial bool ShowResourceButton { get; set; }

    [ObservableProperty]
    public partial string ResourceButtonText { get; set; } = "";

    [ObservableProperty]
    public partial string ResourceButtonToolTip { get; set; } = "";

    private string _resourceGlyph = "\uE896";
    private string _resourceHoverGlyph = "\uE896";

    // 悬停时换成暂停 / 继续图标，表示点击的效果
    public string ResourceButtonGlyph => IsResourceHovered ? _resourceHoverGlyph : _resourceGlyph;

    // 页面在鼠标移入、移出按钮时设置
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResourceButtonGlyph))]
    public partial bool IsResourceHovered { get; set; }

    // 页面按它切换按钮的视觉状态：ResourceNormal / ResourceDim
    [ObservableProperty]
    public partial string ResourceButtonStateName { get; set; } = "ResourceNormal";

    // 进度显示在顶部导航里，主页只管能不能启动
    private void ApplyResource() => IsResourceBlocking = resources.BlocksLaunch;

    private void OnResourceChanged(object? sender, EventArgs e)
    {
        if (_dispatcher is null)
        {
            return;
        }

        ApplyResource();

        // 安装完成后找到游戏
        if (!IsGameFound && resources.Current is null && locator.Locate() is not null)
        {
            IsGameFound = true;
        }

        RefreshInfo();
        _ = RefreshResourceEntryAsync();
    }

    // 读临时目录和剩余空间（在后台线程），再算出两个按钮的样子
    private async Task RefreshResourceEntryAsync()
    {
        var version = ++_resourceVersion;
        var check = checks.Last;
        var task = resources.Current;
        ResourceStaging staging;
        long? free;
        try
        {
            (staging, free) = await Task.Run(() =>
            {
                var info = installs.Get();
                var read = info is not null && check is { LocalVersion: { } from, TargetVersion: { } to }
                    ? ResourceStaging.Read(info.Directory, from, to)
                    : ResourceStaging.None;
                return (read, info is null ? null : FreeSpace(info.Directory));
            });
        }
        catch (Exception)
        {
            return;
        }

        if (_dispatcher is null || version != _resourceVersion)
        {
            return;
        }

        _staging = staging;
        ApplyResourceView(HomeResourcePlanner.Plan(check, task, staging, free));
    }

    private void ApplyResourceView(HomeResourceView view)
    {
        _resourceView = view;
        StartMode = view.StartMode;
        StartText = view.StartText;
        StartToolTip = view.StartToolTip.Length > 0 ? view.StartToolTip : null;

        ShowResourceButton = view.Button != HomeResourceButton.Hidden;
        ResourceButtonText = view.ButtonText;
        ResourceButtonToolTip = view.ButtonToolTip;
        if (!ShowResourceButton)
        {
            IsResourceHovered = false;
        }

        _resourceGlyph = view.Button == HomeResourceButton.Predownloaded ? "\uE73E" : "\uE896";
        _resourceHoverGlyph = view.PredownloadStatus switch
        {
            ResourceTaskStatus.Running => "\uE769",
            ResourceTaskStatus.Paused or ResourceTaskStatus.Failed => "\uE768",
            _ => _resourceGlyph,
        };
        OnPropertyChanged(nameof(ResourceButtonGlyph));

        var paused = view.PredownloadStatus == ResourceTaskStatus.Paused;
        ResourceButtonStateName = view.Button == HomeResourceButton.Predownloaded || paused ? "ResourceDim" : "ResourceNormal";
    }

    // 距上次检查超过 30 分钟才检查；有任务时不检查
    private async Task CheckResourcesIfStaleAsync()
    {
        if (resources.Current is not null || !checks.NeedsCheck(ResourceCheckService.HomeInterval))
        {
            return;
        }

        try
        {
            await Task.Run(() => checks.CheckAsync());
        }
        catch (Exception)
        {
            return;
        }

        if (_dispatcher is not null)
        {
            _ = RefreshResourceEntryAsync();
        }
    }

    // 点击时才读：剩余空间、官方启动器是否在运行
    private async Task<ResourceEnvironment> ReadEnvironmentAsync()
    {
        var gameRunning = watcher.State is GameRunState.Running or GameRunState.Launching;
        var connected = resources.IsConnected;
        var (free, launcherRunning) = await Task.Run(() =>
        {
            var directory = locator.Locate();
            return directory is null
                ? ((long?)null, false)
                : (FreeSpace(directory), officialLauncher.IsRunning(directory));
        });
        return new ResourceEnvironment(free, gameRunning, launcherRunning, connected);
    }

    [RelayCommand]
    private async Task ResourceButtonAsync()
    {
        if (_resourceView is not { } view)
        {
            return;
        }

        var environment = await ReadEnvironmentAsync();
        await RunResourceDecisionAsync(HomeResourcePlanner.OnButton(view, checks.Last, _staging, environment), environment.FreeBytes);
    }

    private async Task RunResourceDecisionAsync(HomeResourceDecision decision, long? freeBytes)
    {
        switch (decision.Step)
        {
            case HomeResourceStep.Start:
                if (await StartResourceAsync(decision, freeBytes) == false)
                {
                    Notify(StartFailed);
                }

                break;

            case HomeResourceStep.Pause:
                await resources.PauseAsync();
                break;

            case HomeResourceStep.Resume:
                if (!await resources.ResumeAsync())
                {
                    Notify(StartFailed);
                }

                break;

            case HomeResourceStep.OpenPage:
                AppNavigation.Go(AppPage.Resource);
                break;

            case HomeResourceStep.Notify when decision.Notice is { } notice:
                Notify(notice);
                break;
        }
    }

    // 需要时先选模式；在选择框里取消时返回 null
    private async Task<bool?> StartResourceAsync(HomeResourceDecision decision, long? freeBytes)
    {
        if (ResourceSpace.AsksMode(decision.Operation, _staging)
            && checks.Last is { TargetVersion: { } target } check
            && ChooseMode is { } choose)
        {
            return await choose(decision.Operation, check, freeBytes) is { } mode
                ? await resources.StartAsync(decision.Operation, target, mode)
                : null;
        }

        return await resources.StartAsync(decision.Operation, decision.TargetVersion);
    }

    private static long? FreeSpace(string directory)
    {
        try
        {
            return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(directory))!).AvailableFreeSpace;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void OnResourceNotice(object? sender, EventArgs e) => ShowResourceNotice();

    private void ShowResourceNotice()
    {
        if (_dispatcher is not null && resources.TakeNotice() is { } notice)
        {
            ResourceNoticeRaised?.Invoke(this, notice);
        }
    }

    // ===== 时长 =====

    [ObservableProperty]
    public partial string TodayText { get; set; } = PlayTimeText.NoRecord;

    private void RefreshPlayTime()
    {
        var summary = playTime.GetSummary();
        TodayText = PlayTimeText.Short(summary, summary.Today);
    }

    // ===== 主账号的结晶波片 =====

    [ObservableProperty]
    public partial bool ShowCommunityRows { get; set; }

    [ObservableProperty]
    public partial string StaminaText { get; set; } = Unknown;

    // 悬停提示：多久回满
    [ObservableProperty]
    public partial string StaminaHint { get; set; } = "";

    private async Task LoadCommunityAsync(bool refreshIfStale)
    {
        CommunityAccount? account;
        GameDataSnapshot? snapshot;
        try
        {
            (account, snapshot) = await Task.Run(() =>
            {
                var main = MainAccount.Find(communityAccounts.GetAll());
                return (main, main is null ? null : communityData.GetCached(main));
            });
        }
        catch (Exception)
        {
            return;
        }

        if (_dispatcher is null)
        {
            return;
        }

        _mainAccount = account;
        _mainSnapshot = snapshot;
        ApplyCommunity();

        if (refreshIfStale && account is not null)
        {
            _ = Task.Run(() => refresher.RefreshIfStaleAsync(account));
        }
    }

    // 没有账号或还没有数据时不显示
    private void ApplyCommunity()
    {
        if (_mainSnapshot?.Daily is not { Energy: { } energy })
        {
            ShowCommunityRows = false;
            return;
        }

        var now = time.GetUtcNow();
        var current = StaminaEstimate.Current(energy, now);
        StaminaText = $"{current}/{energy.Total}";
        StaminaHint = CommunityOverview.StaminaHint(energy, current, now) is { Length: > 0 } hint ? hint : "结晶波片";
        ShowCommunityRows = true;
    }

    private void OnRefreshChanged(object? sender, GameDataRefreshEvent e)
    {
        if (e.Result is null)
        {
            return;
        }

        _dispatcher?.TryEnqueue(() =>
        {
            if (_mainAccount is { } main && CommunityViewSettings.KeyOf(main) == e.AccountKey)
            {
                _ = LoadCommunityAsync(refreshIfStale: false);
                if (e.Result.IsSuccess && !_signNoticeShown)
                {
                    _ = CheckTowerReminderAsync();
                }
            }
        });
    }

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

        IsGameFound = locator.Locate() is not null;
        RefreshInfo();
        ApplyGameState();
        RefreshPlayTime();
        RefreshVideo();
        ApplyResource();
        _ = LoadCommunityAsync(refreshIfStale: true);
        _ = RefreshResourceEntryAsync();
        _ = CheckResourcesIfStaleAsync();

        // 资源任务的提示优先，其他提示等下次
        if (resources.TakeNotice() is { } notice)
        {
            ResourceNoticeRaised?.Invoke(this, notice);
        }
        else
        {
            _ = CheckNoticesAsync();
        }
    }

    // 签到失败优先；没有时再看深塔
    private async Task CheckNoticesAsync()
    {
        _signNoticeShown = await CheckSignReportAsync();
        if (!_signNoticeShown)
        {
            await CheckTowerReminderAsync();
        }
    }

    // 深塔快结束：每期每种只提醒一次
    private async Task CheckTowerReminderAsync()
    {
        Notice? notice;
        try
        {
            notice = await Task.Run(towerReminder.Check);
        }
        catch (Exception)
        {
            return;
        }

        if (notice is not null && _dispatcher is not null)
        {
            SignNoticeRaised?.Invoke(this, notice);
        }
    }

    // 有没看过的签到失败报告时提示一次，然后标记为已看；返回是否提示了
    private async Task<bool> CheckSignReportAsync()
    {
        Notice? notice;
        try
        {
            notice = await Task.Run<Notice?>(() =>
            {
                var report = signSettings.GetReport();
                if (report is null || SignMessages.HomeNotice(report) is not { } found)
                {
                    return null;
                }

                signSettings.SetReport(report with { Seen = true });
                return found;
            });
        }
        catch (Exception)
        {
            return false;
        }

        if (notice is not null && _dispatcher is not null)
        {
            SignNoticeRaised?.Invoke(this, notice);
            return true;
        }

        return false;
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

    // 每分钟一次：时长和体力推算一起更新
    private void OnPlayTimeChanged(object? sender, EventArgs e) => _dispatcher?.TryEnqueue(() =>
    {
        RefreshPlayTime();
        ApplyCommunity();
    });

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
