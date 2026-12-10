using Xiyin.Core.Game;

namespace Xiyin.Tests.Game;

public sealed class LaunchMessagesTests
{
    private static readonly ResourceBundle Uhd = new("UHD", "uhd", "3.8.0");

    [Fact]
    public void 正常启动_成功提示_写明包体()
    {
        var notice = LaunchMessages.For(new LaunchOutcome(GameLaunchResult.Started, Uhd));

        Assert.Equal(NoticeKind.Success, notice.Kind);
        Assert.Equal("游戏启动中", notice.Title);
        Assert.Contains("极致", notice.Text);
    }

    [Fact]
    public void 正常启动但没有包体_说明用的是自定义参数()
    {
        var notice = LaunchMessages.For(new LaunchOutcome(GameLaunchResult.Started));

        Assert.Contains("自定义参数中的", notice.Text);
    }

    [Fact]
    public void 有多个包体_提示可以在设置中切换()
    {
        var notice = LaunchMessages.For(new LaunchOutcome(GameLaunchResult.Started, Uhd, HasOtherBundles: true));

        Assert.Equal(NoticeKind.Info, notice.Kind);
        Assert.Equal("已使用极致包体启动", notice.Title);
    }

    [Fact]
    public void 自定义启动程序不存在_出错提示写明路径()
    {
        var notice = LaunchMessages.For(new LaunchOutcome(GameLaunchResult.CustomProgramNotFound, ProgramPath: @"E:\Mods\WWMI\WWMI Loader.exe"));

        Assert.Equal(NoticeKind.Error, notice.Kind);
        Assert.Equal("找不到自定义启动程序", notice.Title);
        Assert.Contains(@"E:\Mods\WWMI\WWMI Loader.exe", notice.Text);
    }

    [Fact]
    public void 选了自定义但没选程序_提示去设置里选择()
    {
        var notice = LaunchMessages.For(new LaunchOutcome(GameLaunchResult.CustomProgramNotFound));

        Assert.Contains("还没有选择程序", notice.Text);
    }

    [Theory]
    [InlineData(GameLaunchResult.AlreadyRunning, NoticeKind.Info, "游戏已在运行")]
    [InlineData(GameLaunchResult.GameNotFound, NoticeKind.Warning, "未找到游戏")]
    [InlineData(GameLaunchResult.BundleNotFound, NoticeKind.Error, "无法确定资源包体")]
    [InlineData(GameLaunchResult.Cancelled, NoticeKind.Warning, "已取消启动")]
    [InlineData(GameLaunchResult.Failed, NoticeKind.Error, "启动失败")]
    public void 其他结果_对应的类型和标题(GameLaunchResult result, NoticeKind kind, string title)
    {
        var notice = LaunchMessages.For(new LaunchOutcome(result));

        Assert.Equal(kind, notice.Kind);
        Assert.Equal(title, notice.Title);
    }

    [Fact]
    public void 找不到包体_提示可以重新读取游戏信息()
    {
        Assert.Contains("重新读取游戏信息", LaunchMessages.For(new LaunchOutcome(GameLaunchResult.BundleNotFound)).Text);
    }

    [Fact]
    public void 重新读取成功_写明版本和包体()
    {
        var info = new GameInstallInfo(@"E:\Game", [Uhd], DateTimeOffset.Now);

        var notice = LaunchMessages.Reimported(info, null);

        Assert.Equal(NoticeKind.Success, notice.Kind);
        Assert.Equal("版本 3.8.0 · 极致", notice.Text);
    }

    [Fact]
    public void 重新读取没有包体_警告并说明保留原记录()
    {
        var notice = LaunchMessages.Reimported(new GameInstallInfo(@"E:\Game", [], DateTimeOffset.Now), null);

        Assert.Equal(NoticeKind.Warning, notice.Kind);
        Assert.Contains("保留", notice.Text);
    }

    [Fact]
    public void 重新读取时找不到游戏_提示选择目录()
    {
        Assert.Equal("未找到游戏", LaunchMessages.Reimported(null, null).Title);
    }

    [Fact]
    public void 选择目录_找到和没找到()
    {
        Assert.Equal(NoticeKind.Success, LaunchMessages.DirectoryFound(@"E:\Game").Kind);
        Assert.Equal(NoticeKind.Error, LaunchMessages.DirectoryInvalid().Kind);
    }

    [Fact]
    public void 启动超时_警告并写明等待时长()
    {
        var notice = LaunchMessages.LaunchTimedOut();

        Assert.Equal(NoticeKind.Warning, notice.Kind);
        Assert.Equal("没有检测到游戏", notice.Title);
        Assert.Contains("60 秒", notice.Text);
    }

    [Theory]
    [InlineData(NoticeKind.Info, 4)]
    [InlineData(NoticeKind.Success, 4)]
    [InlineData(NoticeKind.Warning, 4)]
    [InlineData(NoticeKind.Error, 8)]
    public void 显示时长_出错8秒_其他4秒(NoticeKind kind, int seconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(seconds), new Notice(kind, "", "").DisplayTime);
    }
}