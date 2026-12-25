using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using Xiyin.Core.Game;
using Xiyin.Core.Resource;
using Xiyin.Services;

namespace Xiyin.Features.Resource;

// 资源管理页显示的状态；按钮和菜单的操作在 ResourceViewModel.Actions.cs
public sealed partial class ResourceViewModel(
    IResourceCheckService checks,
    ResourceCheckRetry checkRetry,
    ResourceTaskMonitor monitor,
    StagedDownloads staged,
    PendingDiscardStore discards,
    IGameInstallStore installs,
    IGameLocator locator,
    IGameWatcher watcher,
    IOfficialLauncherMonitor officialLauncher,
    IFolderPicker folderPicker,
    TimeProvider time) : ObservableObject
{
    private DispatcherQueue? _dispatcher;
    private ResourcePrimaryAction _action;
    private bool _checking;
    private bool _gameRunning;
    private bool _launcherRunning;
    private long? _freeBytes;
    private ResourceStaging _staging = ResourceStaging.None;

    // 卸载、选择游戏目录的结果，和任务结果一样显示在提示条里
    private Notice? _localResult;

    // 取消任务后等着删除的文件
    private PendingDiscard? _discard;

    // 页面设置：预下载、更新前弹出全量 / 精简选择框，取消时返回 null
    public Func<ResourceOperation, ResourceCheckResult, long?, Task<ResourceMode?>>? ChooseMode { get; set; }

    // ===== 状态卡 =====

    [ObservableProperty]
    public partial string StatusTitle { get; set; } = "—";

    [ObservableProperty]
    public partial string StatusSummary { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusGlyph), nameof(IsStatusBusy))]
    public partial ResourceStatusIcon StatusIcon { get; set; }

    public bool IsStatusBusy => StatusIcon == ResourceStatusIcon.Checking;

    public string StatusGlyph => StatusIcon switch
    {
        ResourceStatusIcon.UpToDate => "\uE930",
        ResourceStatusIcon.Update => "\uE777",
        ResourceStatusIcon.Predownload => "\uE896",
        ResourceStatusIcon.Checking => "\uE72C",
        ResourceStatusIcon.Warning => "\uE7BA",
        ResourceStatusIcon.Error => "\uE783",
        _ => "\uE946",
    };

    [ObservableProperty]
    public partial string LocationText { get; set; } = "";

    [ObservableProperty]
    public partial string CheckedText { get; set; } = "";

    [ObservableProperty]
    public partial string BundleText { get; set; } = "";

    // 没找到游戏时显示“安装游戏…”“选择已安装的游戏…”
    [ObservableProperty]
    public partial bool ShowGameChoices { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PrimaryCommand))]
    public partial bool CanRunPrimary { get; set; }

    [ObservableProperty]
    public partial string PrimaryText { get; set; } = "检查更新";

    // ===== 提示条 =====

    [ObservableProperty]
    public partial bool IsBannerOpen { get; set; }

    [ObservableProperty]
    public partial InfoBarSeverity BannerSeverity { get; set; }

    [ObservableProperty]
    public partial string BannerTitle { get; set; } = "";

    [ObservableProperty]
    public partial string BannerText { get; set; } = "";

    // ===== 取消任务后的提示条 =====

    [ObservableProperty]
    public partial bool HasDiscard { get; set; }

    [ObservableProperty]
    public partial string DiscardText { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ContinueDiscardedCommand))]
    public partial bool CanContinueDiscarded { get; set; }

    // ===== 任务卡 =====

    [ObservableProperty]
    public partial bool HasTask { get; set; }

    [ObservableProperty]
    public partial string TaskTitle { get; set; } = "";

    [ObservableProperty]
    public partial string TaskDetail { get; set; } = "";

    [ObservableProperty]
    public partial double TaskPercent { get; set; }

    [ObservableProperty]
    public partial bool IsTaskPaused { get; set; }

    [ObservableProperty]
    public partial bool IsTaskFailed { get; set; }

    [ObservableProperty]
    public partial string PauseResumeText { get; set; } = "暂停";

    // 修复、更新会改游戏文件
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RepairCommand))]
    public partial bool CanRepair { get; set; }

    // ===== 页面进入与离开 =====

    public void Activate()
    {
        if (_dispatcher is not null)
        {
            return;
        }

        _dispatcher = DispatcherQueue.GetForCurrentThread();
        monitor.Changed += OnTaskChanged;
        watcher.Changed += OnGameChanged;
        checkRetry.Changed += OnCheckCompleted;

        RefreshEnvironment();
        Refresh();
        if (monitor.Current is null && checks.NeedsCheck(ResourceCheckService.PageInterval))
        {
            _ = CheckAsync();
        }
    }

    public void Deactivate()
    {
        monitor.Changed -= OnTaskChanged;
        watcher.Changed -= OnGameChanged;
        checkRetry.Changed -= OnCheckCompleted;
        _dispatcher = null;
    }

    private void OnTaskChanged(object? sender, EventArgs e) => Refresh();

    // 检查结束（包括自动重试）、不再重试时
    private void OnCheckCompleted() => _dispatcher?.TryEnqueue(Refresh);

    private void OnGameChanged(object? sender, GameEvent e) => _dispatcher?.TryEnqueue(() =>
    {
        RefreshEnvironment();
        Refresh();
    });

    // 游戏、官方启动器是否在运行，剩余空间：进入页面、游戏状态变化、检查后读取
    private void RefreshEnvironment()
    {
        var directory = locator.Locate();
        _gameRunning = watcher.State is GameRunState.Running or GameRunState.Launching;
        _launcherRunning = directory is not null && officialLauncher.IsRunning(directory);
        _freeBytes = directory is null ? null : DiskSpace.FreeBytes(directory);
        LocationText = directory is null
            ? "未找到游戏目录"
            : _freeBytes is { } free ? $"{directory} · 剩余 {ResourceText.Size(free)}" : directory;
    }

    private void Refresh()
    {
        // 已安装的包体一起管理
        var info = installs.Get();
        var bundles = info?.Bundles.Where(b => b.Version is not null).ToList() ?? [];
        var check = checks.Last;
        var task = monitor.Current;

        var staging = info is not null && check is { LocalVersion: { } from, TargetVersion: { } to }
            ? ResourceStaging.Read(info.Directory, from, to)
            : ResourceStaging.None;
        _staging = staging;
        var view = ResourceStatusPlanner.Plan(check, task, staging, InstalledPacks.LowestOf(bundles), _checking);

        StatusTitle = view.Title;
        StatusSummary = view.Summary;
        StatusIcon = view.Icon;
        CheckedText = ResourceText.CheckNote(check, checks.LastFailed, checkRetry.IsPending, time.GetLocalNow());
        BundleText = string.Join("、", bundles.Select(b => b.DisplayName));
        _action = view.Action;
        PrimaryText = view.ActionText;

        RefreshTask(task);
        RefreshBanner(check, staging, task);
        RefreshDiscard(task);
        CanRunPrimary = !_checking && monitor.IsConnected && IsAllowed(view.Action, check, staging);
        CanRepair = monitor.IsConnected && task is null && !_gameRunning && !_launcherRunning && info is not null;
        ShowGameChoices = info is null && task is null;
    }

    private void RefreshTask(ResourceProgress? task)
    {
        HasTask = task is not null;
        if (task is null)
        {
            return;
        }

        TaskTitle = ResourceText.Title(task);
        TaskDetail = ResourceText.Detail(task);
        TaskPercent = task.Transfer.Fraction * 100;
        IsTaskPaused = task.Status == ResourceTaskStatus.Paused;
        IsTaskFailed = task.Status == ResourceTaskStatus.Failed;
        PauseResumeText = task.Status == ResourceTaskStatus.Running ? "暂停" : "继续";
    }

    private void RefreshDiscard(ResourceProgress? task)
    {
        _discard = task is null && monitor.IsConnected && discards.Get() is { } pending && Directory.Exists(pending.Folder)
            ? pending
            : null;
        if (_discard is not null)
        {
            // 消失时保留文字，淡出过程中不变空
            DiscardText = ResourceText.DiscardNote(_discard);
        }

        HasDiscard = _discard is not null;
        CanContinueDiscarded = _discard is not null
            && (_discard.Operation == ResourceOperation.Predownload || (!_gameRunning && !_launcherRunning));
    }

    // 开始前的限制：游戏或官方启动器在运行时不改游戏文件；空间不够不开始
    private bool IsAllowed(ResourcePrimaryAction action, ResourceCheckResult? check, ResourceStaging staging) => action switch
    {
        ResourcePrimaryAction.Update => !_gameRunning && !_launcherRunning && HasSpaceFor(check, staging),
        ResourcePrimaryAction.Predownload => HasSpaceFor(check, staging),
        ResourcePrimaryAction.Resume => monitor.Current?.Operation == ResourceOperation.Predownload || (!_gameRunning && !_launcherRunning),
        _ => true,
    };

    // 按精简模式判断，全量放不下时选择框里再拦
    private bool HasSpaceFor(ResourceCheckResult? check, ResourceStaging staging) =>
        ResourceSpace.Enough(check, staging, _freeBytes, ResourceMode.Minimal);

    private void RefreshBanner(ResourceCheckResult? check, ResourceStaging staging, ResourceProgress? task)
    {
        if (!monitor.IsConnected)
        {
            ShowBanner(InfoBarSeverity.Warning, "后台进程未运行", "资源任务由后台进程执行，正在重新连接。");
        }
        else if (_gameRunning && task?.Operation != ResourceOperation.Predownload)
        {
            ShowBanner(InfoBarSeverity.Informational, "游戏运行中", "退出游戏后再更新或修复。");
        }
        else if (_launcherRunning)
        {
            ShowBanner(InfoBarSeverity.Warning, "官方启动器正在运行", "请先关闭官方启动器。两者同时修改游戏目录会损坏游戏文件。");
        }
        else if (check is { State: ResourceCheckState.UpdateAvailable or ResourceCheckState.PredownloadAvailable }
                 && task is null
                 && !HasSpaceFor(check, staging))
        {
            ShowBanner(InfoBarSeverity.Warning, "磁盘空间不足",
                $"需要约 {ResourceText.Size(ResourceSpace.Needed(check, staging, ResourceMode.Minimal))}，游戏所在磁盘剩余 {ResourceText.Size(_freeBytes ?? 0)}。");
        }
        else if ((monitor.LastResult ?? _localResult) is { } result && task is null)
        {
            ShowBanner(
                result.Kind switch
                {
                    NoticeKind.Error => InfoBarSeverity.Error,
                    NoticeKind.Warning => InfoBarSeverity.Warning,
                    _ => InfoBarSeverity.Success,
                },
                result.Title,
                result.Text);
        }
        else
        {
            IsBannerOpen = false;
        }
    }

    private void ShowBanner(InfoBarSeverity severity, string title, string text)
    {
        BannerSeverity = severity;
        BannerTitle = title;
        BannerText = text;
        IsBannerOpen = true;
    }

    // 用户关掉提示条：上次的结果不再显示
    public void CloseBanner()
    {
        IsBannerOpen = false;
        monitor.ClearLastResult();
        _localResult = null;
    }
}
