using System.Globalization;

namespace Xiyin.Core.Resource;

public static class ResourceProgressText
{
    public const string AppName = "汐音";

    // 托盘图标的悬停文字，例如“汐音 · 正在下载 62%”
    public static string TrayTip(ResourceProgress? progress) => progress is null ? AppName : progress.Status switch
    {
        ResourceTaskStatus.Running => $"{AppName} · {Action(progress)}{Percent(progress)}",
        ResourceTaskStatus.Paused => $"{AppName} · 已暂停{Percent(progress)}",
        ResourceTaskStatus.Failed => $"{AppName} · {Failed(progress.Operation)}",
        _ => AppName,
    };

    public static string Action(ResourceProgress progress) => progress.Stage switch
    {
        ResourceStage.Preparing => "正在准备",
        ResourceStage.Downloading => progress.Operation switch
        {
            ResourceOperation.Predownload => "正在预下载",
            ResourceOperation.Repair => "正在修复",
            _ => "正在下载",
        },
        ResourceStage.Patching => "正在合成",
        ResourceStage.Verifying => "正在校验",
        ResourceStage.Replacing => "正在替换",
        ResourceStage.Recording => "正在写入记录",
        ResourceStage.Inspecting => "正在核对已下载部分",
        _ => "正在处理",
    };

    public static string Failed(ResourceOperation operation) => operation switch
    {
        ResourceOperation.Repair => "修复失败",
        ResourceOperation.Predownload => "预下载失败",
        ResourceOperation.Install => "安装失败",
        _ => "更新失败",
    };

    // 没有总量（准备阶段）时不显示百分比
    private static string Percent(ResourceProgress progress) =>
        progress.Transfer.TotalBytes <= 0
            ? ""
            : " " + ((int)Math.Floor(progress.Transfer.Fraction * 100)).ToString(CultureInfo.InvariantCulture) + "%";
}
