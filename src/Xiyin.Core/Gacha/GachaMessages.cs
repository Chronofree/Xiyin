using Xiyin.Core.Game;

namespace Xiyin.Core.Gacha;

public static class GachaMessages
{
    private const string OpenRecord = "请在游戏里打开一次「唤取 → 唤取记录」，再点“更新记录”。";
    private const string SavedExpired = "上次保存的链接已过期。";

    public static bool IsTransient(GachaUpdateOutcome outcome) =>
        outcome is
        {
            Kind: GachaUpdateKind.SyncFailed,
            Sync.Failure.Status: GachaApiStatus.NetworkError or GachaApiStatus.Timeout or GachaApiStatus.HttpError,
        };

    public static Notice For(GachaUpdateOutcome outcome, GachaCatalog catalog)
    {
        var expired = outcome.SavedLinkExpired ? SavedExpired : "";
        return outcome.Kind switch
        {
            GachaUpdateKind.Updated => new(NoticeKind.Success, "已更新",
                $"新增 {GachaText.Count(outcome.Sync?.Added ?? 0)} 条记录。"),
            GachaUpdateKind.UpToDate => new(NoticeKind.Info, "已是最新", "没有新的记录。"),
            GachaUpdateKind.NoRecords => new(NoticeKind.Warning, "没有获取到记录",
                "如果抽过卡，请在游戏里重新打开「唤取 → 唤取记录」，再点“更新记录”。"),
            GachaUpdateKind.NoGameDirectory => new(NoticeKind.Warning, "找不到游戏目录",
                $"{expired}请先在主页选择鸣潮的安装目录，或者用“粘贴链接”。"),
            GachaUpdateKind.NeedOpenRecord => new(NoticeKind.Warning, "没有找到唤取记录链接",
                expired + OpenRecord),
            GachaUpdateKind.LoggingDisabled => new(NoticeKind.Warning, "游戏日志被关闭了",
                $"{expired}汐音要从游戏日志里读取唤取记录链接。点“开启日志”会修改游戏的 Engine.ini（会先备份）。"),
            GachaUpdateKind.LogUnreadable => new(NoticeKind.Warning, "暂时读不了游戏日志",
                $"{expired}日志文件正被占用，请稍后再试。"),
            GachaUpdateKind.SyncFailed => SyncFailed(outcome, catalog),
            _ => new(NoticeKind.Error, "获取记录时出错", outcome.Error ?? ""),
        };
    }

    public static Notice For(LoggingEnableOutcome outcome) => outcome.Kind switch
    {
        LoggingEnableKind.Enabled => new(NoticeKind.Success, "已开启游戏日志",
            $"原文件已备份为 {Path.GetFileName(outcome.BackupPath)}。请重启游戏，打开一次「唤取 → 唤取记录」，再点“更新记录”。"),
        LoggingEnableKind.AlreadyEnabled => new(NoticeKind.Info, "游戏日志已经是开启状态",
            "请重启游戏，打开一次「唤取 → 唤取记录」，再点“更新记录”。"),
        LoggingEnableKind.GameRunning => new(NoticeKind.Warning, "请先退出游戏",
            "游戏运行时修改的设置可能被游戏覆盖。退出游戏后再点“开启日志”。"),
        LoggingEnableKind.NoGameDirectory => new(NoticeKind.Warning, "找不到游戏目录",
            "请先在主页选择鸣潮的安装目录。"),
        _ => new(NoticeKind.Error, "无法修改 Engine.ini", outcome.Error ?? ""),
    };

    public static Notice For(GachaExportOutcome outcome) => outcome.Kind switch
    {
        GachaExportKind.Exported => new(NoticeKind.Success, "已导出",
            $"{GachaText.Count(outcome.Count)} 条记录已保存到 {Path.GetFileName(outcome.Path)}。"),
        GachaExportKind.NoRecords => new(NoticeKind.Warning, "没有可导出的记录", "这个账号还没有抽卡记录。"),
        _ => new(NoticeKind.Error, "导出失败", outcome.Error ?? ""),
    };

    public static Notice For(GachaImportOutcome outcome) => outcome.Kind switch
    {
        GachaImportKind.Imported when outcome.Added > 0 => new(NoticeKind.Success, "已导入",
            $"{ImportedWho(outcome)}文件里 {GachaText.Count(outcome.InFile)} 条，新增 {GachaText.Count(outcome.Added)} 条。"),
        GachaImportKind.Imported => new(NoticeKind.Info, "没有新的记录",
            $"{ImportedWho(outcome)}文件里的 {GachaText.Count(outcome.InFile)} 条记录本机都已有。"),
        GachaImportKind.Invalid => new(NoticeKind.Warning, "文件格式不对",
            $"{Describe(outcome.Parse)}整个文件都没有导入。"),
        GachaImportKind.Unreadable => new(NoticeKind.Error, "无法读取文件", outcome.Error ?? ""),
        _ => new(NoticeKind.Error, "导入失败", $"{outcome.Error}本次没有导入任何记录。"),
    };

    public static Notice For(GachaDeleteOutcome outcome) =>
        new(NoticeKind.Success, "已删除",
            $"UID {GachaText.MaskUid(outcome.PlayerId)} 的 {GachaText.Count(outcome.Deleted)} 条抽卡记录已删除。");

    private static string ImportedWho(GachaImportOutcome outcome) =>
        outcome.Players.Count == 1
            ? $"UID {GachaText.MaskUid(outcome.Players[0].PlayerId)}："
            : $"{outcome.Players.Count} 个账号，";

    private static string Describe(GachaExchangeParseResult? parse) => parse is null ? "" : parse.Error switch
    {
        GachaExchangeError.InvalidJson => "这不是有效的 JSON 文件。",
        GachaExchangeError.NoWuwaSection => "文件里没有鸣潮的抽卡记录（缺少 wuwa 部分）。",
        GachaExchangeError.InvalidPlayer => $"第 {parse.PlayerIndex} 个账号：{parse.Detail}。",
        GachaExchangeError.InvalidRecord or GachaExchangeError.IdMismatch =>
            $"第 {parse.PlayerIndex} 个账号的第 {parse.RecordIndex} 条记录：{parse.Detail}。",
        _ => "",
    };

    public static Notice CatalogInvalid() =>
        new(NoticeKind.Warning, "pools.json 格式不对", "数据目录里的 pools.json 无法识别，已改用内置的卡池数据。");

    public static Notice LoadFailed(string error) =>
        new(NoticeKind.Error, "读取本地记录失败", error);

    public static Notice LinkInvalid() =>
        new(NoticeKind.Warning, "链接无法识别",
            "请粘贴完整的唤取记录链接（以 https://aki-gm-resources.aki-game.com 开头）。");

    private static Notice SyncFailed(GachaUpdateOutcome outcome, GachaCatalog catalog)
    {
        var pool = outcome.Sync?.FailedPoolType is { } type ? catalog.Find(type).Name : "未知卡池";
        var where = $"在「{pool}」失败，本次没有保存任何记录。";
        if (outcome.Sync?.Failure is not { } failure)
        {
            return new(NoticeKind.Error, "获取记录时出错", where);
        }

        var reopen = outcome.Source == GachaLinkSource.Manual
            ? "请重新复制链接后再试。"
            : "请在游戏里重新打开「唤取 → 唤取记录」后再试。";

        return failure.Status switch
        {
            GachaApiStatus.ServerError => new(NoticeKind.Error, "服务器拒绝了请求",
                $"服务器返回：{failure.Message ?? "没有说明"}（代码 {failure.Code}）。链接可能已过期，{reopen}{where}"),
            GachaApiStatus.HttpError => new(NoticeKind.Error, "服务器出错",
                $"HTTP {failure.Code}，请稍后再试。{where}"),
            GachaApiStatus.Timeout => new(NoticeKind.Error, "请求超时",
                $"请检查网络后重试。{where}"),
            GachaApiStatus.NetworkError => new(NoticeKind.Error, "网络连接失败",
                $"请检查网络后重试。{where}"),
            _ => new(NoticeKind.Error, "无法识别返回的数据",
                $"接口可能有变化。{where}"),
        };
    }
}