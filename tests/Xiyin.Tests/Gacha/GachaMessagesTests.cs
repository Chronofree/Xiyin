using Xiyin.Core.Gacha;
using Xiyin.Core.Game;

namespace Xiyin.Tests.Gacha;

public sealed class GachaMessagesTests
{
    private static readonly GachaCatalog Catalog = GachaCatalogProvider.LoadBuiltIn();

    [Fact]
    public void 已更新_成功提示_写明新增条数()
    {
        var sync = new GachaSyncResult(true, "100000001", 1234, new Dictionary<int, int>());

        var notice = GachaMessages.For(new GachaUpdateOutcome(GachaUpdateKind.Updated, GachaLinkSource.Log, sync), Catalog);

        Assert.Equal(NoticeKind.Success, notice.Kind);
        Assert.Contains("新增 1,234 条", notice.Text);
    }

    [Theory]
    [InlineData(GachaUpdateKind.UpToDate, NoticeKind.Info, "已是最新")]
    [InlineData(GachaUpdateKind.NoRecords, NoticeKind.Warning, "没有获取到记录")]
    [InlineData(GachaUpdateKind.NoGameDirectory, NoticeKind.Warning, "找不到游戏目录")]
    [InlineData(GachaUpdateKind.NeedOpenRecord, NoticeKind.Warning, "没有找到唤取记录链接")]
    [InlineData(GachaUpdateKind.LoggingDisabled, NoticeKind.Warning, "游戏日志被关闭了")]
    [InlineData(GachaUpdateKind.LogUnreadable, NoticeKind.Warning, "暂时读不了游戏日志")]
    public void 各种结果的标题(GachaUpdateKind kind, NoticeKind expectedKind, string title)
    {
        var notice = GachaMessages.For(new GachaUpdateOutcome(kind), Catalog);

        Assert.Equal(expectedKind, notice.Kind);
        Assert.Equal(title, notice.Title);
        Assert.DoesNotContain("过期", notice.Text);
    }

    [Fact]
    public void 保存的链接过期_开头说明()
    {
        var notice = GachaMessages.For(
            new GachaUpdateOutcome(GachaUpdateKind.NeedOpenRecord, GachaLinkSource.Saved, SavedLinkExpired: true), Catalog);

        Assert.StartsWith("上次保存的链接已过期。", notice.Text);
    }

    [Fact]
    public void 服务器拒绝_写出原话代码和卡池()
    {
        var notice = GachaMessages.For(Failed(GachaApiStatus.ServerError, GachaLinkSource.Log, code: -1, message: "链接已失效"), Catalog);

        Assert.Equal(NoticeKind.Error, notice.Kind);
        Assert.Contains("服务器返回：链接已失效（代码 -1）", notice.Text);
        Assert.Contains("在游戏里重新打开", notice.Text);
        Assert.Contains("在「角色常驻唤取」失败，本次没有保存任何记录。", notice.Text);
    }

    [Fact]
    public void 手动链接被拒绝_提示重新复制()
    {
        var notice = GachaMessages.For(Failed(GachaApiStatus.ServerError, GachaLinkSource.Manual), Catalog);

        Assert.Contains("重新复制链接", notice.Text);
    }

    [Theory]
    [InlineData(GachaApiStatus.HttpError, "服务器出错")]
    [InlineData(GachaApiStatus.Timeout, "请求超时")]
    [InlineData(GachaApiStatus.NetworkError, "网络连接失败")]
    [InlineData(GachaApiStatus.InvalidResponse, "无法识别返回的数据")]
    public void 其他失败的标题(GachaApiStatus status, string title)
    {
        var notice = GachaMessages.For(Failed(status, GachaLinkSource.Log, code: 502), Catalog);

        Assert.Equal(NoticeKind.Error, notice.Kind);
        Assert.Equal(title, notice.Title);
        Assert.EndsWith("本次没有保存任何记录。", notice.Text);
    }

    [Fact]
    public void HTTP错误写出状态码()
    {
        var notice = GachaMessages.For(Failed(GachaApiStatus.HttpError, GachaLinkSource.Log, code: 502), Catalog);

        Assert.StartsWith("HTTP 502", notice.Text);
    }

    [Fact]
    public void 出异常_显示原因()
    {
        var notice = GachaMessages.For(new GachaUpdateOutcome(GachaUpdateKind.Failed, Error: "数据库被锁住"), Catalog);

        Assert.Equal(NoticeKind.Error, notice.Kind);
        Assert.Equal("数据库被锁住", notice.Text);
    }

    [Fact]
    public void 开启日志成功_只写备份文件名()
    {
        var notice = GachaMessages.For(new LoggingEnableOutcome(
            LoggingEnableKind.Enabled, @"D:\Games\Config\Engine.ini.xiyin-20261117-170000.bak"));

        Assert.Equal(NoticeKind.Success, notice.Kind);
        Assert.Contains("Engine.ini.xiyin-20261117-170000.bak", notice.Text);
        Assert.DoesNotContain(@"D:\Games", notice.Text);
    }

    [Theory]
    [InlineData(LoggingEnableKind.AlreadyEnabled, NoticeKind.Info)]
    [InlineData(LoggingEnableKind.GameRunning, NoticeKind.Warning)]
    [InlineData(LoggingEnableKind.NoGameDirectory, NoticeKind.Warning)]
    [InlineData(LoggingEnableKind.Failed, NoticeKind.Error)]
    public void 开启日志的其他结果(LoggingEnableKind kind, NoticeKind expected)
    {
        Assert.Equal(expected, GachaMessages.For(new LoggingEnableOutcome(kind)).Kind);
    }

    [Theory]
    [InlineData(GachaApiStatus.NetworkError, true)]
    [InlineData(GachaApiStatus.Timeout, true)]
    [InlineData(GachaApiStatus.HttpError, true)]
    [InlineData(GachaApiStatus.ServerError, false)]
    [InlineData(GachaApiStatus.InvalidResponse, false)]
    public void 网络类失败_用小提示(GachaApiStatus status, bool expected)
    {
        Assert.Equal(expected, GachaMessages.IsTransient(Failed(status, GachaLinkSource.Log)));
    }

    [Theory]
    [InlineData(GachaUpdateKind.LoggingDisabled)]
    [InlineData(GachaUpdateKind.NeedOpenRecord)]
    [InlineData(GachaUpdateKind.NoGameDirectory)]
    [InlineData(GachaUpdateKind.Failed)]
    public void 需要处理的情况_用提示条(GachaUpdateKind kind)
    {
        Assert.False(GachaMessages.IsTransient(new GachaUpdateOutcome(kind)));
    }

    [Fact]
    public void 导出成功_只写文件名()
    {
        var notice = GachaMessages.For(new GachaExportOutcome(GachaExportKind.Exported, 1234, @"D:\备份\Xiyin-抽卡记录-100000001-20261117.json"));

        Assert.Equal(NoticeKind.Success, notice.Kind);
        Assert.Equal("1,234 条记录已保存到 Xiyin-抽卡记录-100000001-20261117.json。", notice.Text);
    }

    [Fact]
    public void 导入_有新增_写明账号和条数()
    {
        var notice = GachaMessages.For(Imported(added: 2));

        Assert.Equal(NoticeKind.Success, notice.Kind);
        Assert.Equal("UID 100***001：文件里 2 条，新增 2 条。", notice.Text);
    }

    [Fact]
    public void 导入_没有新增_普通信息()
    {
        var notice = GachaMessages.For(Imported(added: 0));

        Assert.Equal(NoticeKind.Info, notice.Kind);
        Assert.Equal("没有新的记录", notice.Title);
    }

    [Fact]
    public void 导入_格式不对_指出第几条和原因()
    {
        var parse = GachaExchangeParseResult.Fail(GachaExchangeError.InvalidRecord, 1, 2, "缺少 name");

        var notice = GachaMessages.For(new GachaImportOutcome(GachaImportKind.Invalid, [], Parse: parse));

        Assert.Equal(NoticeKind.Warning, notice.Kind);
        Assert.Equal("第 1 个账号的第 2 条记录：缺少 name。整个文件都没有导入。", notice.Text);
    }

    [Fact]
    public void 导入_不是JSON()
    {
        var parse = GachaExchangeParseResult.Fail(GachaExchangeError.InvalidJson);

        var notice = GachaMessages.For(new GachaImportOutcome(GachaImportKind.Invalid, [], Parse: parse));

        Assert.StartsWith("这不是有效的 JSON 文件。", notice.Text);
    }

    [Fact]
    public void 删除_写明账号和条数()
    {
        var notice = GachaMessages.For(new GachaDeleteOutcome("100000001", 1034, LinkCleared: true));

        Assert.Equal("UID 100***001 的 1,034 条抽卡记录已删除。", notice.Text);
    }

    private static GachaImportOutcome Imported(int added) =>
        new(GachaImportKind.Imported,
            [new GachaExchangePlayer("100000001", GachaRecordIds.Assign("100000001", 1,
                [GachaSamples.Item("2026-11-12 11:16:30"), GachaSamples.Item("2026-11-12 11:16:22")]))],
            added);

    private static GachaUpdateOutcome Failed(GachaApiStatus status, GachaLinkSource source, int? code = null, string? message = null) =>
        new(GachaUpdateKind.SyncFailed, source,
            new GachaSyncResult(false, "100000001", 0, new Dictionary<int, int>(), 3, GachaApiResult.Fail(status, code, message)));
}