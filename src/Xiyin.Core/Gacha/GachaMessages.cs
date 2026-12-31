using Xiyin.Core.Game;

namespace Xiyin.Core.Gacha;

public static class GachaMessages
{
    private const string OpenRecord = "请在游戏中打开一次「唤取 → 唤取记录」，再点击“更新记录”。";
    private const string SavedExpired = "上次保存的链接已过期。";
    private const string EnableLoggingHint =
        "汐音需要从游戏日志中读取唤取记录链接。点击“开启日志”将修改游戏的 Engine.ini（修改前自动备份）。";
    private const string LogBusy = "日志文件正被占用，请稍后再试。";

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
            GachaUpdateKind.Updated => WithAdjustment(
                new(NoticeKind.Success, "已更新", $"新增 {GachaText.Count(outcome.Sync?.Added ?? 0)} 条记录。"),
                outcome.Sync?.Adjustment),
            GachaUpdateKind.UpToDate => WithAdjustment(
                new(NoticeKind.Info, "已是最新", "没有新的记录。"), outcome.Sync?.Adjustment),
            GachaUpdateKind.NoRecords => new(NoticeKind.Warning, "未获取到记录",
                "如果已有抽卡记录，请在游戏中重新打开「唤取 → 唤取记录」，再点击“更新记录”。"),
            GachaUpdateKind.NoGameDirectory => new(NoticeKind.Warning, "未找到游戏目录",
                $"{expired}请先在主页选择鸣潮的安装目录，或者用“粘贴链接”。"),
            GachaUpdateKind.NeedOpenRecord => new(NoticeKind.Warning, "未找到唤取记录链接",
                expired + OpenRecord),
            GachaUpdateKind.LoggingDisabled => new(NoticeKind.Warning, "游戏日志已关闭",
                expired + EnableLoggingHint),
            GachaUpdateKind.LogUnreadable => new(NoticeKind.Warning, "暂时无法读取游戏日志",
                expired + LogBusy),
            GachaUpdateKind.SyncFailed => SyncFailed(outcome, catalog),
            _ => new(NoticeKind.Error, "获取记录失败", outcome.Error ?? ""),
        };
    }

    // 复制链接前的检查没通过；通过时返回 null
    public static Notice? For(GachaLinkCheck check) => check switch
    {
        { Link: not null } => null,
        { Failure: { } failure } => failure.Status switch
        {
            GachaApiStatus.HttpError => new(NoticeKind.Error, "未能确认链接是否有效", $"服务器错误（HTTP {failure.Code}），请稍后再试。"),
            GachaApiStatus.InvalidResponse => new(NoticeKind.Error, "未能确认链接是否有效", "无法识别服务器返回的数据，接口可能有变化。"),
            _ => new(NoticeKind.Error, "未能确认链接是否有效", "请检查网络后重试。"),
        },
        { Problem: GachaUpdateKind.NoGameDirectory } => new(NoticeKind.Warning, "未找到游戏目录",
            $"{(check.Expired ? SavedExpired : "")}请先在主页选择鸣潮的安装目录。"),
        { Problem: GachaUpdateKind.LoggingDisabled } => new(NoticeKind.Warning, "游戏日志已关闭",
            $"{(check.Expired ? SavedExpired : "")}{EnableLoggingHint}"),
        { Problem: GachaUpdateKind.LogUnreadable } => new(NoticeKind.Warning, "暂时无法读取游戏日志",
            $"{(check.Expired ? SavedExpired : "")}{LogBusy}"),
        _ => new(NoticeKind.Warning, check.Expired ? "链接已失效" : "未找到唤取记录链接",
            "请在游戏中打开一次「唤取 → 唤取记录」，再复制链接。"),
    };

    // 复制前的说明；otherAccount：链接不是当前账号的
    public static string CopyLinkWarning(bool otherAccount) => otherAccount
        ? "链接包含该账号的 UID 和查询凭证。链接失效前，拿到它的人可以查看抽卡记录，请仅用于信任的网站，不要公开发布。"
        : "链接包含你的 UID 和查询凭证。链接失效前，拿到它的人可以查看你的抽卡记录，请仅用于信任的网站，不要公开发布。";

    // 链接不是当前账号的
    public static string CopyLinkMismatch(string linkPlayerId, string currentPlayerId)
    {
        var (link, current) = GachaText.MaskUidPair(linkPlayerId, currentPlayerId);
        return $"此链接属于 UID {link}，当前选中的是 UID {current}。";
    }

    public static Notice LinkCopied() => new(NoticeKind.Success, "已复制链接", "");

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
        GachaImportKind.Imported when outcome.Added > 0 => WithAdjustment(
            new(NoticeKind.Success, "已导入",
                $"{ImportedWho(outcome)}文件中 {GachaText.Count(outcome.InFile)} 条，新增 {GachaText.Count(outcome.Added)} 条。{SkippedCompleted(outcome)}"),
            outcome.Adjustment),
        GachaImportKind.Imported => new(NoticeKind.Info, "没有新的记录",
            outcome.SkippedCompleted > 0
                ? $"{ImportedWho(outcome)}{SkippedCompleted(outcome)}"
                : $"{ImportedWho(outcome)}文件中的 {GachaText.Count(outcome.InFile)} 条记录均已存在于本机。"),
        GachaImportKind.Invalid => new(NoticeKind.Warning, "文件格式不正确",
            $"{Describe(outcome.Parse)}未导入任何记录。"),
        GachaImportKind.Unreadable => new(NoticeKind.Error, "无法读取文件", outcome.Error ?? ""),
        _ => new(NoticeKind.Error, "导入失败", $"{outcome.Error}本次未导入任何记录。"),
    };

    // 能识别时返回 null
    public static Notice? For(GachaFileCheck check) => check.Kind switch
    {
        GachaFileKind.Data or GachaFileKind.Completion => null,
        GachaFileKind.Unreadable => new(NoticeKind.Error, "无法读取文件", check.Reason),
        _ => new(NoticeKind.Warning, "无法导入这个文件",
            $"{check.Reason}。请选择“导出…”保存的 JSON 或表格，或者填好的补全模板。"),
    };

    // 可以导入、需要修改时返回 null，由对话框说明
    public static Notice? For(GachaCompletionPlan plan) => plan.Kind switch
    {
        GachaCompletionKind.Ready or GachaCompletionKind.Invalid => null,
        GachaCompletionKind.NothingNew => new(NoticeKind.Info, "没有新的记录",
            plan.Skipped == 0
                ? "表格中没有填写记录。"
                : $"表格中的 {GachaText.Count(plan.Skipped)} 条记录均已存在于本机。"),
        GachaCompletionKind.NeedOfficialRecords => NeedOfficialRecords(),
        _ => new(NoticeKind.Error, "无法读取文件", plan.Error ?? ""),
    };

    public static Notice NeedOfficialRecords() => new(NoticeKind.Warning, "请先更新一次抽卡记录",
        "补全的表格要导入到已有记录的账号，自动补齐的三星和四星也从官方记录里选取。" + OpenRecord);

    public static string Describe(GachaSheetProblem problem) =>
        problem.Line > 0 ? $"第 {problem.Line} 行：{problem.Text}。" : $"{problem.Text}。";

    // 确认框里的一行，比如“2024/06/01 · 角色活动唤取 · 长离 · 第 40 抽，前面补 39 条”
    public static string Describe(GachaCompletionChange change, GachaCatalog catalog)
    {
        var pulls = change.PullsBefore is { } before
            ? $"第 {before} 抽 → 第 {change.Pulls} 抽"
            : $"第 {change.Pulls} 抽";
        var filled = change.Filled > 0 ? $"，前面补 {change.Filled} 条" : "";
        return $"{GachaText.Date(change.Record.Time)} · {catalog.Find(change.Record.PoolType).DisplayName}"
            + $" · {change.Record.Name} · {pulls}{filled}";
    }

    public static Notice TemplateSaved(GachaExportOutcome outcome) => outcome.Kind == GachaExportKind.Exported
        ? new(NoticeKind.Success, "已保存模板",
            $"{Path.GetFileName(outcome.Path)}。填写并保存后，再打开“补全记录…”选择这个文件。")
        : For(outcome);

    public static Notice Completed(GachaCompletionPlan plan) =>
        new(NoticeKind.Success, "已导入",
            $"新增 {GachaText.Count(plan.Manual)} 条手动记录，自动补齐 {GachaText.Count(plan.Simulated)} 条模拟记录。");

    public static Notice CompletedDeleted(int count) =>
        new(NoticeKind.Success, "已删除", $"{GachaText.Count(count)} 条补全的记录已删除，官方记录没有变化。");

    public static Notice For(GachaDeleteOutcome outcome) =>
        new(NoticeKind.Success, "已删除",
            $"UID {GachaText.MaskUid(outcome.PlayerId)} 的 {GachaText.Count(outcome.Deleted)} 条抽卡记录已删除。");

    // 补全的记录有变化时加上说明；需要用户核对时改成警告
    private static Notice WithAdjustment(Notice notice, GachaAdjustment? adjustment)
    {
        if (adjustment is null)
        {
            return notice;
        }

        var text = notice.Text;
        if (adjustment.Replaced > 0)
        {
            text += $"{GachaText.Count(adjustment.Replaced)} 条补全的记录已由官方记录代替。";
        }

        if (adjustment.Dropped.Count > 0)
        {
            text += $"补全的{Names(adjustment.Dropped)}不在官方记录里，已经去掉，请核对日期。";
        }

        if (adjustment.Suspects.Count > 0)
        {
            text += $"{Names(adjustment.Suspects)}在相近的日期还有一条补全的记录，请核对是否重复。";
        }

        return new Notice(
            adjustment.Dropped.Count + adjustment.Suspects.Count > 0 ? NoticeKind.Warning : notice.Kind, notice.Title, text);
    }

    private static string Names(IReadOnlyList<string> names) =>
        string.Join('、', names.Distinct().Select(n => $"“{n}”"));

    private static string SkippedCompleted(GachaImportOutcome outcome) =>
        outcome.SkippedCompleted == 0
            ? ""
            : $"文件里另有 {GachaText.Count(outcome.SkippedCompleted)} 条补全的记录没有导入，因为本机的这些卡池已有补全的记录。";

    private static string ImportedWho(GachaImportOutcome outcome) =>
        outcome.Players.Count == 1
            ? $"UID {GachaText.MaskUid(outcome.Players[0].PlayerId)}："
            : $"{outcome.Players.Count} 个账号，";

    private static string Describe(GachaExchangeParseResult? parse) => parse is null ? "" : parse.Error switch
    {
        GachaExchangeError.InvalidJson => "文件不是有效的 JSON 格式。",
        GachaExchangeError.NoWuwaSection => "文件中没有鸣潮的抽卡记录（缺少 wuwa 部分）。",
        GachaExchangeError.InvalidSheet => $"{parse.Detail}。",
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