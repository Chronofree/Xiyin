using Xiyin.Core.Game;

namespace Xiyin.Core.Gacha;

public static class GachaMessages
{
    private const string OpenRecord = "请在游戏中打开一次「唤取 → 唤取记录」，再点击“更新记录”。";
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
            GachaUpdateKind.NoRecords => new(NoticeKind.Warning, "未获取到记录",
                "如果已有抽卡记录，请在游戏中重新打开「唤取 → 唤取记录」，再点击“更新记录”。"),
            GachaUpdateKind.NoGameDirectory => new(NoticeKind.Warning, "未找到游戏目录",
                $"{expired}请先在主页选择鸣潮的安装目录，或者用“粘贴链接”。"),
            GachaUpdateKind.NeedOpenRecord => new(NoticeKind.Warning, "未找到唤取记录链接",
                expired + OpenRecord),
            GachaUpdateKind.LoggingDisabled => new(NoticeKind.Warning, "游戏日志已关闭",
                $"{expired}汐音需要从游戏日志中读取唤取记录链接。点击“开启日志”将修改游戏的 Engine.ini（修改前自动备份）。"),
            GachaUpdateKind.LogUnreadable => new(NoticeKind.Warning, "暂时无法读取游戏日志",
                $"{expired}日志文件正被占用，请稍后再试。"),
            GachaUpdateKind.SyncFailed => SyncFailed(outcome, catalog),
            _ => new(NoticeKind.Error, "获取记录失败", outcome.Error ?? ""),
        };
    }

    public static Notice For(LoggingEnableOutcome outcome) => outcome.Kind switch
    {
        LoggingEnableKind.Enabled => new(NoticeKind.Success, "已开启游戏日志",
            $"原文件已备份为 {Path.GetFileName(outcome.BackupPath)}。请重启游戏，打开一次「唤取 → 唤取记录」，再点击“更新记录”。"),
        LoggingEnableKind.AlreadyEnabled => new(NoticeKind.Info, "游戏日志已经是开启状态",
            "请重启游戏，打开一次「唤取 → 唤取记录」，再点击“更新记录”。"),
        LoggingEnableKind.GameRunning => new(NoticeKind.Warning, "请先退出游戏",
            "游戏运行时修改的设置可能被游戏覆盖。退出游戏后再点击“开启日志”。"),
        LoggingEnableKind.NoGameDirectory => new(NoticeKind.Warning, "未找到游戏目录",
            "请先在主页选择鸣潮的安装目录。"),
        _ => new(NoticeKind.Error, "无法修改 Engine.ini", outcome.Error ?? ""),
    };

    public static Notice For(GachaExportOutcome outcome) => outcome.Kind switch
    {
        GachaExportKind.Exported => new(NoticeKind.Success, "已导出",
            $"{GachaText.Count(outcome.Count)} 条记录已保存到 {Path.GetFileName(outcome.Path)}。"),
        GachaExportKind.NoRecords => new(NoticeKind.Warning, "暂无可导出的记录", "该账号暂无抽卡记录。"),
        _ => new(NoticeKind.Error, "导出失败", outcome.Error ?? ""),
    };

    public static Notice For(GachaImportOutcome outcome) => outcome.Kind switch
    {
        GachaImportKind.Imported when outcome.Added > 0 => new(NoticeKind.Success, "已导入",
            $"{ImportedWho(outcome)}文件中 {GachaText.Count(outcome.InFile)} 条，新增 {GachaText.Count(outcome.Added)} 条。"),
        GachaImportKind.Imported => new(NoticeKind.Info, "没有新的记录",
            $"{ImportedWho(outcome)}文件中的 {GachaText.Count(outcome.InFile)} 条记录均已存在于本机。"),
        GachaImportKind.Invalid => new(NoticeKind.Warning, "文件格式不正确",
            $"{Describe(outcome.Parse)}未导入任何记录。"),
        GachaImportKind.Unreadable => new(NoticeKind.Error, "无法读取文件", outcome.Error ?? ""),
        _ => new(NoticeKind.Error, "导入失败", $"{outcome.Error}本次未导入任何记录。"),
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
        GachaExchangeError.InvalidJson => "文件不是有效的 JSON 格式。",
        GachaExchangeError.NoWuwaSection => "文件中没有鸣潮的抽卡记录（缺少 wuwa 部分）。",
        GachaExchangeError.InvalidPlayer => $"第 {parse.PlayerIndex} 个账号：{parse.Detail}。",
        GachaExchangeError.InvalidRecord or GachaExchangeError.IdMismatch =>
            $"第 {parse.PlayerIndex} 个账号的第 {parse.RecordIndex} 条记录：{parse.Detail}。",
        _ => "",
    };

    public static Notice CatalogInvalid() =>
        new(NoticeKind.Warning, "pools.json 格式不正确", "数据目录中的 pools.json 无法识别，已改用内置的卡池数据。");

    public static Notice LinkInvalid() =>
        new(NoticeKind.Warning, "链接无法识别",
            "请粘贴完整的唤取记录链接（以 https://aki-gm-resources.aki-game.com 开头）。");

    private static Notice SyncFailed(GachaUpdateOutcome outcome, GachaCatalog catalog)
    {
        var pool = outcome.Sync?.FailedPoolType is { } type ? catalog.Find(type).Name : "未知卡池";
        var where = $"在「{pool}」失败，本次未保存任何记录。";
        if (outcome.Sync?.Failure is not { } failure)
        {
            return new(NoticeKind.Error, "获取记录失败", where);
        }

        var reopen = outcome.Source == GachaLinkSource.Manual
            ? "请重新复制链接后再试。"
            : "请在游戏中重新打开「唤取 → 唤取记录」后再试。";

        return failure.Status switch
        {
            GachaApiStatus.ServerError => new(NoticeKind.Error, "服务器拒绝了请求",
                $"服务器返回：{failure.Message ?? "没有说明"}（代码 {failure.Code}）。链接可能已过期，{reopen}{where}"),
            GachaApiStatus.HttpError => new(NoticeKind.Error, "服务器错误",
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