using Xiyin.Core.Game;

namespace Xiyin.Core.Resource;

// 主页“开始游戏”左边的胶囊按钮
public enum HomeResourceButton
{
    Hidden,
    Predownload,
    Predownloading,
    Predownloaded,
}

// “开始游戏”按钮做什么
public enum HomeStartMode
{
    Launch,
    Update,
    ResumeUpdate,
}

// Progress：0–1；PredownloadStatus：有预下载任务时它的状态，点按钮按它暂停或继续
public sealed record HomeResourceView(
    HomeResourceButton Button,
    string ButtonText,
    string ButtonToolTip,
    double Progress,
    HomeStartMode StartMode,
    string StartText,
    string StartToolTip,
    ResourceTaskStatus? PredownloadStatus = null);

// FreeBytes 读不到时为 null；Connected：后台进程连着
public sealed record ResourceEnvironment(long? FreeBytes, bool GameRunning, bool LauncherRunning, bool Connected);

public enum HomeResourceStep
{
    Launch,
    Start,
    Pause,
    Resume,
    OpenPage,
    Notify,
}

public sealed record HomeResourceDecision(
    HomeResourceStep Step,
    ResourceOperation Operation = ResourceOperation.Update,
    string? TargetVersion = null,
    Notice? Notice = null);

// 需要的空间：预下载只算下载量；预下载过或更新中断的不再算下载量，并按当时的模式计算
public static class ResourceSpace
{
    // 精简模式没有大小时按全量算
    public static (long Download, long Required) SizesOf(ResourceCheckResult check, ResourceMode mode) =>
        mode == ResourceMode.Minimal && check.Minimal is { } minimal
            ? (minimal.DownloadBytes, minimal.RequiredBytes)
            : (check.DownloadBytes, check.RequiredBytes);

    public static long Needed(ResourceCheckResult check, ResourceStaging staging, ResourceMode mode = ResourceMode.Full)
    {
        if (check.State == ResourceCheckState.PredownloadAvailable)
        {
            return SizesOf(check, mode).Download;
        }

        if (staging.Predownloaded || staging.Interrupted)
        {
            var (download, required) = SizesOf(check, staging.Mode);
            return required - download;
        }

        return SizesOf(check, mode).Required;
    }

    // 开始前是否弹框选模式：大版本的预下载、没预下载过也没中断的更新才选；
    // 版本内的小更新和其余情况沿用记录里的模式
    public static bool AsksMode(ResourceOperation operation, ResourceCheckResult? check, ResourceStaging staging) =>
        check?.Minimal is not null
        && !ResourceUpdatePlanner.IsMinorUpdate(check.LocalVersion, check.TargetVersion)
        && (operation == ResourceOperation.Predownload
            || (operation == ResourceOperation.Update && !staging.Predownloaded && !staging.Interrupted));

    // 读不到剩余空间时不拦；开始前按精简模式判断，全量放不下时选择框里再拦
    public static bool Enough(
        ResourceCheckResult? check, ResourceStaging staging, long? freeBytes, ResourceMode mode = ResourceMode.Full) =>
        check is null || freeBytes is not { } free || free >= Needed(check, staging, mode);
}

public static class HomeResourcePlanner
{
    public const string LaunchText = "开始游戏";
    public const string UpdateText = "更新游戏";
    public const string ResumeText = "继续更新";

    public static readonly Notice BackgroundMissing = new(NoticeKind.Warning, "后台进程未运行", "资源任务由后台进程执行，请稍后再试。");
    public static readonly Notice GameRunning = new(NoticeKind.Info, "游戏运行中", "退出游戏后再更新。");
    public static readonly Notice LauncherRunning = new(NoticeKind.Warning, "官方启动器正在运行", "请先关闭官方启动器再更新。");

    public static HomeResourceView Plan(ResourceCheckResult? check, ResourceProgress? task, ResourceStaging staging, long? freeBytes)
    {
        var (mode, startText, startTip) = PlanStart(check, task, staging);
        var (button, text, tip, progress) = PlanButton(check, task, staging, freeBytes);
        var status = task is { Operation: ResourceOperation.Predownload } pre ? pre.Status : (ResourceTaskStatus?)null;
        return new HomeResourceView(button, text, tip, progress, mode, startText, startTip, status);
    }

    // 点胶囊按钮：预下载直接开始，进行中暂停，暂停或出错时继续；已预下载去资源管理页
    public static HomeResourceDecision OnButton(
        HomeResourceView view, ResourceCheckResult? check, ResourceStaging staging, ResourceEnvironment environment)
    {
        if (view.Button is not (HomeResourceButton.Predownload or HomeResourceButton.Predownloading))
        {
            return new HomeResourceDecision(HomeResourceStep.OpenPage);
        }

        if (!environment.Connected)
        {
            return Notify(BackgroundMissing);
        }

        if (view.Button == HomeResourceButton.Predownloading)
        {
            return new HomeResourceDecision(view.PredownloadStatus == ResourceTaskStatus.Running
                ? HomeResourceStep.Pause
                : HomeResourceStep.Resume);
        }

        return ResourceSpace.Enough(check, staging, environment.FreeBytes, ResourceMode.Minimal)
            ? new HomeResourceDecision(HomeResourceStep.Start, ResourceOperation.Predownload, check?.TargetVersion)
            : new HomeResourceDecision(HomeResourceStep.OpenPage);
    }

    // 点“开始游戏 / 更新游戏 / 继续更新”
    public static HomeResourceDecision OnStart(
        HomeResourceView view, ResourceCheckResult? check, ResourceStaging staging, ResourceEnvironment environment)
    {
        if (view.StartMode == HomeStartMode.Launch)
        {
            return new HomeResourceDecision(HomeResourceStep.Launch);
        }

        if (!environment.Connected)
        {
            return Notify(BackgroundMissing);
        }

        if (environment.GameRunning)
        {
            return Notify(GameRunning);
        }

        if (environment.LauncherRunning)
        {
            return Notify(LauncherRunning);
        }

        if (view.StartMode == HomeStartMode.ResumeUpdate)
        {
            return new HomeResourceDecision(HomeResourceStep.Resume);
        }

        return ResourceSpace.Enough(check, staging, environment.FreeBytes, ResourceMode.Minimal)
            ? new HomeResourceDecision(HomeResourceStep.Start, ResourceOperation.Update, check?.TargetVersion)
            : new HomeResourceDecision(HomeResourceStep.OpenPage);
    }

    private static (HomeStartMode, string, string) PlanStart(ResourceCheckResult? check, ResourceProgress? task, ResourceStaging staging)
    {
        if (task is { Operation: ResourceOperation.Update, Status: ResourceTaskStatus.Paused or ResourceTaskStatus.Failed })
        {
            return (HomeStartMode.ResumeUpdate, ResumeText, "上次更新未完成，可继续更新");
        }

        if (check is not { State: ResourceCheckState.UpdateAvailable })
        {
            return (HomeStartMode.Launch, LaunchText, "");
        }

        var tip = staging.Interrupted
            ? "上次更新未完成，可继续更新"
            : staging.Predownloaded
                ? $"{check.TargetVersion} 已预下载，从合成开始"
                : $"{check.LocalVersion} → {check.TargetVersion} · 需下载约 {ResourceText.Size(check.DownloadBytes)}";
        return (HomeStartMode.Update, staging.Interrupted ? ResumeText : UpdateText, tip);
    }

    private static (HomeResourceButton, string, string, double) PlanButton(
        ResourceCheckResult? check, ResourceProgress? task, ResourceStaging staging, long? freeBytes)
    {
        if (task is { Operation: ResourceOperation.Predownload } pre)
        {
            var transfer = pre.Transfer;
            var percent = transfer.TotalBytes > 0 ? $" {ResourceText.Percent(transfer)}%" : "";
            return pre.Status switch
            {
                ResourceTaskStatus.Paused => (HomeResourceButton.Predownloading, "预下载已暂停" + percent, "已暂停，点击继续", transfer.Fraction),
                ResourceTaskStatus.Failed => (HomeResourceButton.Predownloading, "预下载失败",
                    ResourceText.Error(pre.Error, pre.ErrorDetail) + "，点击重试", transfer.Fraction),
                _ => (HomeResourceButton.Predownloading, "预下载中" + percent, ResourceText.Detail(pre) + "\n点击暂停", transfer.Fraction),
            };
        }

        // 更新、修复进行中时不显示
        if (task is not null || check is not { State: ResourceCheckState.PredownloadAvailable })
        {
            return (HomeResourceButton.Hidden, "", "", 0);
        }

        if (staging.Predownloaded)
        {
            return (HomeResourceButton.Predownloaded, $"{check.TargetVersion} 已预下载", "开服后可直接更新", 1);
        }

        var tip = $"需下载约 {ResourceText.Size(check.DownloadBytes)}";
        if (freeBytes is { } free)
        {
            tip += ResourceSpace.Enough(check, staging, free, ResourceMode.Minimal)
                ? $" · 磁盘剩余 {ResourceText.Size(free)}"
                : $" · 空间不足，磁盘剩余 {ResourceText.Size(free)}";
        }

        return (HomeResourceButton.Predownload, $"预下载 {check.TargetVersion}", tip, 0);
    }

    private static HomeResourceDecision Notify(Notice notice) => new(HomeResourceStep.Notify, Notice: notice);
}
