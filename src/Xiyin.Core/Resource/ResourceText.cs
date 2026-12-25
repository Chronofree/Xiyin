using System.Globalization;
using Xiyin.Core.Game;

namespace Xiyin.Core.Resource;

// 资源管理的显示文字：大小、速度、剩余时间、任务进度、出错原因、完成提示
public static class ResourceText
{
    private const double Kb = 1024;
    private const double Mb = Kb * 1024;
    private const double Gb = Mb * 1024;

    // 按 1024 进位，与资源管理器显示的剩余空间一致
    public static string Size(long bytes) => bytes switch
    {
        >= (long)Gb => (bytes / Gb).ToString("0.0", CultureInfo.InvariantCulture) + " GB",
        >= (long)Mb => Math.Round(bytes / Mb).ToString(CultureInfo.InvariantCulture) + " MB",
        _ => Math.Max(1, Math.Round(bytes / Kb)).ToString(CultureInfo.InvariantCulture) + " KB",
    };

    public static string Speed(double bytesPerSecond) => bytesPerSecond >= Mb
        ? (bytesPerSecond / Mb).ToString("0.0", CultureInfo.InvariantCulture) + " MB/s"
        : Math.Round(bytesPerSecond / Kb).ToString(CultureInfo.InvariantCulture) + " KB/s";

    public static string Remaining(TimeSpan remaining)
    {
        var minutes = (int)Math.Ceiling(remaining.TotalMinutes);
        if (minutes <= 1)
        {
            return "不到 1 分钟";
        }

        if (minutes < 60)
        {
            return $"约 {minutes} 分钟";
        }

        var hours = minutes / 60;
        var rest = minutes % 60;
        return rest == 0 ? $"约 {hours} 小时" : $"约 {hours} 小时 {rest} 分钟";
    }

    public static int Percent(TransferSnapshot transfer) => (int)Math.Floor(transfer.Fraction * 100);

    // 任务卡第二行：已完成 / 总量 · 速度 · 剩余时间
    public static string Detail(ResourceProgress progress)
    {
        var transfer = progress.Transfer;
        if (progress.Status == ResourceTaskStatus.Failed)
        {
            return Error(progress.Error, progress.ErrorDetail);
        }

        if (transfer.TotalBytes <= 0)
        {
            return progress.Status == ResourceTaskStatus.Paused ? "已暂停" : "正在读取清单";
        }

        var parts = new List<string> { $"{Size(transfer.DoneBytes)} / {Size(transfer.TotalBytes)}" };
        if (progress.Status == ResourceTaskStatus.Running)
        {
            if (transfer.BytesPerSecond is { } speed && speed > 0)
            {
                parts.Add(SpeedLabel(progress.Stage) + Speed(speed));
            }

            if (transfer.Remaining is { } remaining)
            {
                parts.Add(Remaining(remaining));
            }
        }

        return string.Join(" · ", parts);
    }

    // 下载阶段是网络速度，合成、替换时是写硬盘的速度
    private static string SpeedLabel(ResourceStage stage) => stage switch
    {
        ResourceStage.Downloading => "下载 ",
        ResourceStage.Patching or ResourceStage.Replacing => "写入 ",
        _ => "处理 ",
    };

    // 任务卡标题：正在下载 3.9.0、已暂停、更新出错
    public static string Title(ResourceProgress progress) => progress.Status switch
    {
        ResourceTaskStatus.Paused => "已暂停",
        ResourceTaskStatus.Failed => ResourceProgressText.Failed(progress.Operation),
        _ => WithVersion(ResourceProgressText.Action(progress), progress),
    };

    // 主页信息卡的一行
    public static string HomeLine(ResourceProgress progress)
    {
        var transfer = progress.Transfer;
        var percent = transfer.TotalBytes > 0 ? $" · {Percent(transfer)}%" : "";
        switch (progress.Status)
        {
            case ResourceTaskStatus.Paused:
                return "已暂停" + percent;

            case ResourceTaskStatus.Failed:
                return $"{ResourceProgressText.Failed(progress.Operation)}：{Error(progress.Error, null)}";
        }

        var line = WithVersion(ResourceProgressText.Action(progress), progress) + percent;
        if (progress.Stage == ResourceStage.Downloading)
        {
            if (transfer.BytesPerSecond is { } speed && speed > 0)
            {
                line += " · " + Speed(speed);
            }

            if (transfer.Remaining is { } remaining)
            {
                line += " · " + Remaining(remaining);
            }
        }

        return line;
    }

    public static string Error(ResourceError error, string? detail) => error switch
    {
        ResourceError.Network => "网络连接失败",
        ResourceError.DiskFull when long.TryParse(detail, NumberStyles.None, CultureInfo.InvariantCulture, out var bytes) =>
            $"磁盘空间不足，需要约 {Size(bytes)}",
        ResourceError.DiskFull => "磁盘空间不足",
        ResourceError.FileInUse => "文件被其他程序占用",
        ResourceError.VerifyFailed => "下载的文件校验未通过",
        ResourceError.PatchFailed => "补丁合成失败",
        ResourceError.GameNotFound => "未找到游戏",
        ResourceError.GameRunning => "游戏正在运行",
        ResourceError.LauncherRunning => "官方启动器正在运行",
        ResourceError.VersionMismatch => "游戏版本与资源清单不一致，请重新检查更新",
        _ => "未知错误",
    };

    // 任务结束后主页弹一次的提示；还没结束返回 null
    public static Notice? Finished(ResourceProgress progress) => progress.Status switch
    {
        ResourceTaskStatus.Completed => progress.Operation switch
        {
            ResourceOperation.Update => new Notice(NoticeKind.Success, $"已更新到 {progress.TargetVersion}", ""),
            ResourceOperation.Predownload => new Notice(NoticeKind.Success, $"{progress.TargetVersion} 预下载完成", "开服后可直接更新。"),
            ResourceOperation.Install => new Notice(NoticeKind.Success, "安装完成", "游戏文件已就绪，可以开始游戏了。"),
            _ => new Notice(NoticeKind.Success, "校验完成", RepairResult(progress.AffectedFiles ?? 0)),
        },
        ResourceTaskStatus.Failed => new Notice(
            NoticeKind.Error,
            ResourceProgressText.Failed(progress.Operation),
            Error(progress.Error, progress.ErrorDetail) + "。点击打开资源管理页。"),
        _ => null,
    };

    public static string RepairResult(int affected) =>
        affected > 0 ? $"发现 {affected} 个文件有问题，已修复" : "所有文件均正常";

    public static string CheckedAt(DateTimeOffset checkedAt, DateTimeOffset now)
    {
        var local = checkedAt.ToLocalTime();
        return local.Date == now.ToLocalTime().Date
            ? $"检查于 {local:HH:mm}"
            : $"检查于 {local.Month}月{local.Day}日 {local:HH:mm}";
    }

    // 状态区小字里的检查时间；沿用上次结果时说明最近一次失败了
    public static string CheckNote(ResourceCheckResult? last, bool lastFailed, bool retrying, DateTimeOffset now)
    {
        if (last is null)
        {
            return "";
        }

        var checkedAt = CheckedAt(last.CheckedAt, now);
        if (!lastFailed || last.State == ResourceCheckState.Failed)
        {
            return checkedAt;
        }

        return checkedAt + (retrying ? " · 本次检查失败，稍后自动重试" : " · 最近一次检查失败");
    }

    // 已下载的大小，只有下载阶段的进度是下载量；不知道时为 0
    public static long DownloadedBytes(ResourceProgress progress) =>
        progress.Stage == ResourceStage.Downloading ? progress.Transfer.DoneBytes : 0;

    // 取消任务的确认框
    public static string CancelNote(StagedDownload? files, long downloadedBytes) => files switch
    {
        null => "暂无已下载的文件，取消后需要重新开始。",
        { IsReplacing: true } => "更新已开始替换游戏文件，已下载的文件会保留，用于完成更新。",
        _ => $"{Downloaded(downloadedBytes)}会在 {DownloadDiscarder.Delay.TotalMinutes:0} 分钟后删除，退出汐音时也会删除。\n"
            + "删除前可继续下载，无需重新开始。",
    };

    // 取消后的提示条
    public static string DiscardNote(PendingDiscard pending) =>
        $"{Downloaded(pending.Bytes)}将在 {pending.DueAt.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture)} 删除。";

    private static string Downloaded(long bytes) => bytes > 0 ? $"已下载的 {Size(bytes)} " : "已下载的文件";

    // 校验修复不显示版本
    private static string WithVersion(string action, ResourceProgress progress) =>
        progress.Operation == ResourceOperation.Repair || progress.TargetVersion is null
            ? action
            : $"{action} {progress.TargetVersion}";
}
