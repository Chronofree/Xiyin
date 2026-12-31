using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Xiyin.Core.Game;
using Xiyin.Core.Resource;
using Xiyin.Shell;

namespace Xiyin.Features.Launcher;

// 主页的资源入口：预下载胶囊、“更新游戏”按钮和任务提示
public sealed partial class HomeViewModel
{
    // 资源任务完成或出错的提示：点击跳到资源管理页
    public event EventHandler<Notice>? ResourceNoticeRaised;

    // 页面设置：预下载、更新前弹出全量 / 精简选择框，取消时返回 null
    public Func<ResourceOperation, ResourceCheckResult, long?, Task<ResourceMode?>>? ChooseMode { get; set; }

    private static readonly Notice StartFailed = new(NoticeKind.Warning, "未能开始任务", "已有任务正在进行，或后台进程未响应。");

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
                return (read, info is null ? null : DiskSpace.FreeBytes(info.Directory));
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
        if (!await SyncGameInfoAsync() && resources.Current is null && checks.NeedsCheck(ResourceCheckService.HomeInterval))
        {
            await CheckResourcesAsync();
        }
    }

    // 在别处更新过游戏时，重新读取版本并检查更新，返回有没有变化；有任务时不读
    private async Task<bool> SyncGameInfoAsync()
    {
        if (resources.Current is not null || !await Task.Run(installs.Sync))
        {
            return false;
        }

        RefreshInfo();
        await CheckResourcesAsync();
        return true;
    }

    private async Task CheckResourcesAsync()
    {
        try
        {
            await Task.Run(() => checks.CheckAsync());
        }
        catch (Exception)
        {
            // 失败由检查服务记录
        }
    }

    // 每次检查结束（包括自动重试）后刷新两个按钮
    private void OnCheckCompleted() => _dispatcher?.TryEnqueue(() => _ = RefreshResourceEntryAsync());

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
                : (DiskSpace.FreeBytes(directory), officialLauncher.IsRunning(directory));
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

    // 大版本更新先选模式；在选择框里取消时返回 null
    private async Task<bool?> StartResourceAsync(HomeResourceDecision decision, long? freeBytes)
    {
        if (ResourceSpace.AsksMode(decision.Operation, checks.Last, _staging)
            && checks.Last is { TargetVersion: { } target } check
            && ChooseMode is { } choose)
        {
            return await choose(decision.Operation, check, freeBytes) is { } mode
                ? await resources.StartAsync(decision.Operation, target, mode)
                : null;
        }

        return await resources.StartAsync(decision.Operation, decision.TargetVersion);
    }

    private void OnResourceNotice(object? sender, EventArgs e) => ShowResourceNotice();

    private void ShowResourceNotice()
    {
        if (_dispatcher is not null && resources.TakeNotice() is { } notice)
        {
            ResourceNoticeRaised?.Invoke(this, notice);
        }
    }
}
