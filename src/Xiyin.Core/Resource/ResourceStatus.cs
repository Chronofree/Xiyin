namespace Xiyin.Core.Resource;

public enum ResourcePrimaryAction
{
    Check,
    Update,
    Predownload,
    Pause,
    Resume,
}

// 状态说明前面的图标
public enum ResourceStatusIcon
{
    Info,
    UpToDate,
    Update,
    Predownload,
    Checking,
    Warning,
    Error,
}

// 资源管理页状态：标题、说明、图标和唯一的主要按钮
public sealed record ResourceStatusView(
    string Title,
    string Summary,
    ResourcePrimaryAction Action,
    string ActionText,
    ResourceStatusIcon Icon = ResourceStatusIcon.Info);

// 临时目录里记下的进度：是否已预下载、上次更新是否没完成、用的模式
public sealed record ResourceStaging(bool Predownloaded, bool Interrupted, ResourceMode Mode = ResourceMode.Full)
{
    public static readonly ResourceStaging None = new(false, false);

    public static ResourceStaging Read(string gameDirectory, string localVersion, string targetVersion)
    {
        var journal = UpdateJournal.Load(DownloadDirectory.ForVersion(gameDirectory, targetVersion), localVersion);
        return new ResourceStaging(journal.HasPredownloaded, journal.HasReplaced, journal.Mode ?? ResourceMode.Full);
    }
}

public static class ResourceStatusPlanner
{
    private const string Unknown = "—";

    public static ResourceStatusView Plan(
        ResourceCheckResult? check,
        ResourceProgress? task,
        ResourceStaging staging,
        string? localVersion,
        bool checking)
    {
        var view = PlanCheck(check, staging, localVersion);
        if (checking && task is null)
        {
            return view with { Summary = "正在检查更新…", Icon = ResourceStatusIcon.Checking };
        }

        return task?.Status switch
        {
            ResourceTaskStatus.Running => view with { Action = ResourcePrimaryAction.Pause, ActionText = "暂停" },
            ResourceTaskStatus.Paused or ResourceTaskStatus.Failed => view with { Action = ResourcePrimaryAction.Resume, ActionText = "继续" },
            _ => view,
        };
    }

    private static ResourceStatusView PlanCheck(ResourceCheckResult? check, ResourceStaging staging, string? localVersion)
    {
        var local = check?.LocalVersion ?? localVersion ?? Unknown;
        var target = check?.TargetVersion;
        var idle = new ResourceStatusView(local, "", ResourcePrimaryAction.Check, "检查更新");

        switch (check?.State)
        {
            case null:
                return idle with { Summary = "尚未检查" };

            case ResourceCheckState.UpToDate:
                return idle with { Summary = "已是最新版本", Icon = ResourceStatusIcon.UpToDate };

            case ResourceCheckState.GameNotFound:
                return idle with { Title = Unknown, Summary = "未找到游戏，可以安装游戏或选择已安装的游戏", Icon = ResourceStatusIcon.Warning };

            case ResourceCheckState.BundleUnknown:
                return idle with { Summary = "无法确定资源包体，请在主页“⋯”菜单中重新读取游戏信息", Icon = ResourceStatusIcon.Warning };

            case ResourceCheckState.Failed:
                return idle with { Summary = "检查失败：网络连接失败，稍后再试", Icon = ResourceStatusIcon.Error };

            case ResourceCheckState.UpdateAvailable:
                var space = $"需要可用空间约 {ResourceText.Size(ResourceSpace.Needed(check!, staging))}";
                var summary = staging.Interrupted
                    ? $"上次更新未完成，可继续更新 · {space}"
                    : staging.Predownloaded
                        ? $"有新版本 · 已预下载 · {space}"
                        : $"有新版本 · 需下载约 {ResourceText.Size(check!.DownloadBytes)} · {space}";
                return new ResourceStatusView(
                    $"{local} → {target}",
                    summary,
                    ResourcePrimaryAction.Update,
                    staging.Interrupted ? "继续更新" : "更新",
                    staging.Interrupted ? ResourceStatusIcon.Warning : ResourceStatusIcon.Update);

            case ResourceCheckState.PredownloadAvailable:
                return staging.Predownloaded
                    ? idle with { Summary = $"{target} 已预下载，开服后可直接更新", Icon = ResourceStatusIcon.UpToDate }
                    : new ResourceStatusView(
                        local,
                        $"{target} 可以预下载 · 约 {ResourceText.Size(check!.DownloadBytes)} · 需要可用空间约 {ResourceText.Size(check.RequiredBytes)}",
                        ResourcePrimaryAction.Predownload,
                        "预下载",
                        ResourceStatusIcon.Predownload);

            default:
                return idle;
        }
    }
}
