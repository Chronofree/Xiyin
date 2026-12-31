using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class HomeResourcePlannerTests
{
    private const long Gb = 1024L * 1024 * 1024;
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 21, 0, 0, TimeSpan.FromHours(8));
    private static readonly ResourceEnvironment Ready = new(100 * Gb, GameRunning: false, LauncherRunning: false, Connected: true);
    private static readonly ResourceStaging Predownloaded = new(true, false);

    // 下载 14 GB，需要空间 14 + 29 = 43 GB
    private static ResourceCheckResult Check(ResourceCheckState state) => new(
        state, Now, "UHD", "3.8.0", "3.9.0",
        [new PackPlan("common", "3.8.0", "3.9.0", true, 10 * Gb, 5 * Gb), new PackPlan("uhd", "3.8.0", "3.9.0", true, 4 * Gb, 29 * Gb)]);

    private static ResourceProgress Job(ResourceOperation operation, ResourceTaskStatus status, long done = 42, long total = 100) => new(
        operation, "3.9.0", status, ResourceStage.Downloading, new TransferSnapshot(done, total, null, null));

    private static HomeResourceView Plan(
        ResourceCheckResult? check, ResourceProgress? task = null, ResourceStaging? staging = null, long? free = 100 * Gb) =>
        HomeResourcePlanner.Plan(check, task, staging ?? ResourceStaging.None, free);

    // ===== 显示 =====

    [Fact]
    public void 没检查过_不显示按钮_开始游戏()
    {
        var view = Plan(null);

        Assert.Equal(HomeResourceButton.Hidden, view.Button);
        Assert.Equal(HomeStartMode.Launch, view.StartMode);
        Assert.Equal("开始游戏", view.StartText);
    }

    [Fact]
    public void 已是最新_不显示按钮()
    {
        Assert.Equal(HomeResourceButton.Hidden, Plan(Check(ResourceCheckState.UpToDate)).Button);
    }

    [Fact]
    public void 可以预下载_显示版本_悬停显示大小和剩余空间()
    {
        var view = Plan(Check(ResourceCheckState.PredownloadAvailable));

        Assert.Equal(HomeResourceButton.Predownload, view.Button);
        Assert.Equal("预下载 3.9.0", view.ButtonText);
        Assert.Equal("需下载约 14.0 GB · 磁盘剩余 100.0 GB", view.ButtonToolTip);
        Assert.Equal(HomeStartMode.Launch, view.StartMode);
    }

    [Fact]
    public void 可以预下载_空间不够_悬停写明()
    {
        var view = Plan(Check(ResourceCheckState.PredownloadAvailable), free: 5 * Gb);

        Assert.Equal("需下载约 14.0 GB · 空间不足，磁盘剩余 5.0 GB", view.ButtonToolTip);
    }

    [Fact]
    public void 可以预下载_读不到剩余空间_只写大小()
    {
        var view = Plan(Check(ResourceCheckState.PredownloadAvailable), free: null);

        Assert.Equal("需下载约 14.0 GB", view.ButtonToolTip);
    }

    [Fact]
    public void 预下载中_显示百分比和进度()
    {
        var view = Plan(Check(ResourceCheckState.PredownloadAvailable), Job(ResourceOperation.Predownload, ResourceTaskStatus.Running));

        Assert.Equal(HomeResourceButton.Predownloading, view.Button);
        Assert.Equal("预下载中 42%", view.ButtonText);
        Assert.EndsWith("点击暂停", view.ButtonToolTip);
        Assert.Equal(ResourceTaskStatus.Running, view.PredownloadStatus);
        Assert.Equal(0.42, view.Progress, 2);
        Assert.Equal(HomeStartMode.Launch, view.StartMode);
    }

    [Fact]
    public void 预下载还在读清单_不写百分比()
    {
        var view = Plan(Check(ResourceCheckState.PredownloadAvailable),
            Job(ResourceOperation.Predownload, ResourceTaskStatus.Running, 0, 0));

        Assert.Equal("预下载中", view.ButtonText);
    }

    [Fact]
    public void 预下载暂停或出错_仍显示在按钮上()
    {
        var paused = Plan(Check(ResourceCheckState.PredownloadAvailable), Job(ResourceOperation.Predownload, ResourceTaskStatus.Paused));
        Assert.Equal("预下载已暂停 42%", paused.ButtonText);
        Assert.Equal("已暂停，点击继续", paused.ButtonToolTip);

        var failed = Plan(Check(ResourceCheckState.PredownloadAvailable), Job(ResourceOperation.Predownload, ResourceTaskStatus.Failed));
        Assert.Equal(HomeResourceButton.Predownloading, failed.Button);
        Assert.Equal("预下载失败", failed.ButtonText);
        Assert.EndsWith("点击重试", failed.ButtonToolTip);
    }

    [Fact]
    public void 预下载完成()
    {
        var view = Plan(Check(ResourceCheckState.PredownloadAvailable), staging: Predownloaded);

        Assert.Equal(HomeResourceButton.Predownloaded, view.Button);
        Assert.Equal("3.9.0 已预下载", view.ButtonText);
    }

    [Theory]
    [InlineData(ResourceOperation.Repair)]
    [InlineData(ResourceOperation.Update)]
    public void 有更新或修复任务_不显示按钮(ResourceOperation operation)
    {
        var view = Plan(Check(ResourceCheckState.PredownloadAvailable), Job(operation, ResourceTaskStatus.Running));

        Assert.Equal(HomeResourceButton.Hidden, view.Button);
    }

    [Fact]
    public void 开服后有新版本_按钮消失_开始游戏变成更新游戏()
    {
        var view = Plan(Check(ResourceCheckState.UpdateAvailable));

        Assert.Equal(HomeResourceButton.Hidden, view.Button);
        Assert.Equal(HomeStartMode.Update, view.StartMode);
        Assert.Equal("更新游戏", view.StartText);
        Assert.Equal("3.8.0 → 3.9.0 · 需下载约 14.0 GB", view.StartToolTip);
    }

    [Fact]
    public void 预下载过_更新从合成开始()
    {
        var view = Plan(Check(ResourceCheckState.UpdateAvailable), staging: Predownloaded);

        Assert.Equal(HomeStartMode.Update, view.StartMode);
        Assert.Equal("3.9.0 已预下载，从合成开始", view.StartToolTip);
    }

    [Fact]
    public void 上次更新中断_按钮是继续更新()
    {
        var view = Plan(Check(ResourceCheckState.UpdateAvailable), staging: new ResourceStaging(true, true));

        Assert.Equal(HomeStartMode.Update, view.StartMode);
        Assert.Equal("继续更新", view.StartText);
    }

    [Theory]
    [InlineData(ResourceTaskStatus.Paused)]
    [InlineData(ResourceTaskStatus.Failed)]
    public void 更新暂停或出错_按钮是继续更新(ResourceTaskStatus status)
    {
        var view = Plan(Check(ResourceCheckState.UpdateAvailable), Job(ResourceOperation.Update, status));

        Assert.Equal(HomeStartMode.ResumeUpdate, view.StartMode);
        Assert.Equal("继续更新", view.StartText);
    }

    [Fact]
    public void 修复暂停_仍是开始游戏()
    {
        var view = Plan(Check(ResourceCheckState.UpToDate), Job(ResourceOperation.Repair, ResourceTaskStatus.Paused));

        Assert.Equal(HomeStartMode.Launch, view.StartMode);
    }

    // ===== 点胶囊按钮 =====

    [Fact]
    public void 点预下载_空间够_直接开始()
    {
        var check = Check(ResourceCheckState.PredownloadAvailable);
        var decision = HomeResourcePlanner.OnButton(Plan(check), check, ResourceStaging.None, Ready);

        Assert.Equal(new HomeResourceDecision(HomeResourceStep.Start, ResourceOperation.Predownload, "3.9.0"), decision);
    }

    [Fact]
    public void 点预下载_游戏运行中也可以()
    {
        var check = Check(ResourceCheckState.PredownloadAvailable);
        var decision = HomeResourcePlanner.OnButton(Plan(check), check, ResourceStaging.None, Ready with { GameRunning = true, LauncherRunning = true });

        Assert.Equal(HomeResourceStep.Start, decision.Step);
    }

    [Fact]
    public void 全量放不下但精简放得下_可以开始_由选择框决定()
    {
        var check = Check(ResourceCheckState.PredownloadAvailable) with { Minimal = new MinimalSizes(4 * Gb, 6 * Gb) };
        var decision = HomeResourcePlanner.OnButton(Plan(check), check, ResourceStaging.None, Ready with { FreeBytes = 5 * Gb });

        Assert.Equal(HomeResourceStep.Start, decision.Step);
    }

    [Theory]
    [InlineData(ResourceOperation.Predownload, false, false, true)]
    [InlineData(ResourceOperation.Update, false, false, true)]
    [InlineData(ResourceOperation.Update, true, false, false)]
    [InlineData(ResourceOperation.Update, false, true, false)]
    [InlineData(ResourceOperation.Repair, false, false, false)]
    public void 开始前是否选模式(ResourceOperation operation, bool predownloaded, bool interrupted, bool asks)
    {
        var check = ModeCheck("3.9.0", "4.0.0");

        Assert.Equal(asks, ResourceSpace.AsksMode(operation, check, new ResourceStaging(predownloaded, interrupted)));
    }

    [Theory]
    [InlineData("4.0.0", "4.0.1", false)]
    [InlineData("4.0.1", "4.0.3", false)]
    [InlineData("4.0.1", "4.1.0", true)]
    [InlineData("3.9.0", "4.0.0", true)]
    [InlineData("4.0.0", "未知", true)]
    public void 版本内的小更新_不选模式(string from, string to, bool asks)
    {
        Assert.Equal(asks, ResourceSpace.AsksMode(ResourceOperation.Update, ModeCheck(from, to), ResourceStaging.None));
    }

    [Fact]
    public void 没有精简大小_不选模式()
    {
        var check = ModeCheck("3.9.0", "4.0.0") with { Minimal = null };

        Assert.False(ResourceSpace.AsksMode(ResourceOperation.Update, check, ResourceStaging.None));
    }

    private static ResourceCheckResult ModeCheck(string from, string to) =>
        new(ResourceCheckState.UpdateAvailable, DateTimeOffset.UnixEpoch, LocalVersion: from, TargetVersion: to,
            Minimal: new MinimalSizes(4 * Gb, 6 * Gb));

    [Fact]
    public void 点预下载_空间不够_打开资源管理页()
    {
        var check = Check(ResourceCheckState.PredownloadAvailable);
        var decision = HomeResourcePlanner.OnButton(Plan(check), check, ResourceStaging.None, Ready with { FreeBytes = 5 * Gb });

        Assert.Equal(HomeResourceStep.OpenPage, decision.Step);
    }

    [Fact]
    public void 点预下载_后台没连上_提示()
    {
        var check = Check(ResourceCheckState.PredownloadAvailable);
        var decision = HomeResourcePlanner.OnButton(Plan(check), check, ResourceStaging.None, Ready with { Connected = false });

        Assert.Equal(HomeResourceStep.Notify, decision.Step);
        Assert.Same(HomeResourcePlanner.BackgroundMissing, decision.Notice);
    }

    [Fact]
    public void 点预下载中_暂停_游戏运行中也可以()
    {
        var check = Check(ResourceCheckState.PredownloadAvailable);
        var running = Plan(check, Job(ResourceOperation.Predownload, ResourceTaskStatus.Running));

        Assert.Equal(HomeResourceStep.Pause,
            HomeResourcePlanner.OnButton(running, check, ResourceStaging.None, Ready with { GameRunning = true }).Step);
    }

    [Theory]
    [InlineData(ResourceTaskStatus.Paused)]
    [InlineData(ResourceTaskStatus.Failed)]
    public void 点暂停或出错的预下载_继续(ResourceTaskStatus status)
    {
        var check = Check(ResourceCheckState.PredownloadAvailable);
        var view = Plan(check, Job(ResourceOperation.Predownload, status));

        Assert.Equal(HomeResourceStep.Resume, HomeResourcePlanner.OnButton(view, check, ResourceStaging.None, Ready).Step);
    }

    [Fact]
    public void 点预下载中_后台没连上_提示()
    {
        var check = Check(ResourceCheckState.PredownloadAvailable);
        var running = Plan(check, Job(ResourceOperation.Predownload, ResourceTaskStatus.Running));

        Assert.Same(HomeResourcePlanner.BackgroundMissing,
            HomeResourcePlanner.OnButton(running, check, ResourceStaging.None, Ready with { Connected = false }).Notice);
    }

    [Fact]
    public void 点已预下载_打开资源管理页()
    {
        var check = Check(ResourceCheckState.PredownloadAvailable);
        var done = Plan(check, staging: Predownloaded);

        Assert.Equal(HomeResourceStep.OpenPage, HomeResourcePlanner.OnButton(done, check, Predownloaded, Ready).Step);
    }

    // ===== 点开始游戏 / 更新游戏 =====

    [Fact]
    public void 没有新版本_启动游戏()
    {
        var check = Check(ResourceCheckState.UpToDate);

        Assert.Equal(HomeResourceStep.Launch, HomeResourcePlanner.OnStart(Plan(check), check, ResourceStaging.None, Ready).Step);
    }

    [Fact]
    public void 更新游戏_直接开始更新()
    {
        var check = Check(ResourceCheckState.UpdateAvailable);
        var decision = HomeResourcePlanner.OnStart(Plan(check), check, ResourceStaging.None, Ready);

        Assert.Equal(new HomeResourceDecision(HomeResourceStep.Start, ResourceOperation.Update, "3.9.0"), decision);
    }

    [Fact]
    public void 更新游戏_官方启动器在运行_提示()
    {
        var check = Check(ResourceCheckState.UpdateAvailable);
        var decision = HomeResourcePlanner.OnStart(Plan(check), check, ResourceStaging.None, Ready with { LauncherRunning = true });

        Assert.Same(HomeResourcePlanner.LauncherRunning, decision.Notice);
    }

    [Fact]
    public void 更新游戏_游戏在运行_提示()
    {
        var check = Check(ResourceCheckState.UpdateAvailable);
        var decision = HomeResourcePlanner.OnStart(Plan(check), check, ResourceStaging.None, Ready with { GameRunning = true });

        Assert.Same(HomeResourcePlanner.GameRunning, decision.Notice);
    }

    [Fact]
    public void 更新游戏_空间不够_打开资源管理页_预下载过只算合成空间()
    {
        var check = Check(ResourceCheckState.UpdateAvailable);
        var tight = Ready with { FreeBytes = 30 * Gb };

        Assert.Equal(HomeResourceStep.OpenPage, HomeResourcePlanner.OnStart(Plan(check), check, ResourceStaging.None, tight).Step);
        Assert.Equal(HomeResourceStep.Start,
            HomeResourcePlanner.OnStart(Plan(check, staging: Predownloaded), check, Predownloaded, tight).Step);
    }

    [Fact]
    public void 继续更新_恢复暂停的任务()
    {
        var check = Check(ResourceCheckState.UpdateAvailable);
        var view = Plan(check, Job(ResourceOperation.Update, ResourceTaskStatus.Paused));

        Assert.Equal(HomeResourceStep.Resume, HomeResourcePlanner.OnStart(view, check, ResourceStaging.None, Ready).Step);
    }

    // ===== 需要的空间 =====

    [Fact]
    public void 需要的空间()
    {
        Assert.Equal(14 * Gb, ResourceSpace.Needed(Check(ResourceCheckState.PredownloadAvailable), ResourceStaging.None));
        Assert.Equal(43 * Gb, ResourceSpace.Needed(Check(ResourceCheckState.UpdateAvailable), ResourceStaging.None));
        Assert.Equal(29 * Gb, ResourceSpace.Needed(Check(ResourceCheckState.UpdateAvailable), Predownloaded));
        Assert.True(ResourceSpace.Enough(Check(ResourceCheckState.UpdateAvailable), ResourceStaging.None, null));
    }

    [Fact]
    public void 需要的空间_按模式计算_没有精简大小时按全量()
    {
        var predownload = Check(ResourceCheckState.PredownloadAvailable) with { Minimal = new MinimalSizes(8 * Gb, 12 * Gb) };
        var update = Check(ResourceCheckState.UpdateAvailable) with { Minimal = new MinimalSizes(8 * Gb, 12 * Gb) };

        Assert.Equal(8 * Gb, ResourceSpace.Needed(predownload, ResourceStaging.None, ResourceMode.Minimal));
        Assert.Equal(12 * Gb, ResourceSpace.Needed(update, ResourceStaging.None, ResourceMode.Minimal));
        Assert.Equal(4 * Gb, ResourceSpace.Needed(update, new ResourceStaging(true, false, ResourceMode.Minimal)));
        Assert.Equal(29 * Gb, ResourceSpace.Needed(update, Predownloaded, ResourceMode.Minimal));
        Assert.Equal(43 * Gb, ResourceSpace.Needed(Check(ResourceCheckState.UpdateAvailable), ResourceStaging.None, ResourceMode.Minimal));
        Assert.False(ResourceSpace.Enough(update, ResourceStaging.None, 10 * Gb, ResourceMode.Minimal));
    }
}
