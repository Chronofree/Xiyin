using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class ResourceStatusPlannerTests
{
    private const long Gb = 1024L * 1024 * 1024;
    private static readonly DateTimeOffset Now = new(2026, 11, 21, 14, 37, 0, TimeSpan.FromHours(8));

    private static ResourceCheckResult Check(ResourceCheckState state) => new(
        state, Now, "UHD", "3.8.0", "3.9.0",
        [new PackPlan("common", "3.8.0", "3.9.0", true, 10 * Gb, 5 * Gb), new PackPlan("uhd", "3.8.0", "3.9.0", true, 4 * Gb, 29 * Gb)]);

    private static ResourceProgress TaskWith(ResourceTaskStatus status) => new(
        ResourceOperation.Update, "3.9.0", status, ResourceStage.Downloading, new TransferSnapshot(0, 0, null, null));

    [Fact]
    public void 还没检查()
    {
        var view = ResourceStatusPlanner.Plan(null, null, ResourceStaging.None, "3.8.0", checking: false);

        Assert.Equal(new ResourceStatusView("3.8.0", "尚未检查", ResourcePrimaryAction.Check, "检查更新"), view);
    }

    [Fact]
    public void 有新版本_显示下载量和需要的空间()
    {
        var view = ResourceStatusPlanner.Plan(Check(ResourceCheckState.UpdateAvailable), null, ResourceStaging.None, "3.8.0", false);

        Assert.Equal("3.8.0 → 3.9.0", view.Title);
        Assert.Equal("有新版本 · 需下载约 14.0 GB · 需要可用空间约 43.0 GB", view.Summary);
        Assert.Equal(ResourcePrimaryAction.Update, view.Action);
        Assert.Equal("更新", view.ActionText);
    }

    [Fact]
    public void 已预下载_需要的空间不再算下载量()
    {
        var view = ResourceStatusPlanner.Plan(
            Check(ResourceCheckState.UpdateAvailable), null, new ResourceStaging(true, false), "3.8.0", false);

        Assert.Equal("有新版本 · 已预下载 · 需要可用空间约 29.0 GB", view.Summary);
    }

    [Fact]
    public void 上次更新没完成_按钮是继续更新()
    {
        var view = ResourceStatusPlanner.Plan(
            Check(ResourceCheckState.UpdateAvailable), null, new ResourceStaging(true, true), "3.8.0", false);

        Assert.StartsWith("上次更新未完成", view.Summary);
        Assert.Equal("继续更新", view.ActionText);
    }

    [Fact]
    public void 可以预下载_预下载后改为检查更新()
    {
        var before = ResourceStatusPlanner.Plan(Check(ResourceCheckState.PredownloadAvailable), null, ResourceStaging.None, "3.8.0", false);
        Assert.Equal(ResourcePrimaryAction.Predownload, before.Action);
        Assert.Equal("3.9.0 可以预下载 · 约 14.0 GB · 需要可用空间约 43.0 GB", before.Summary);

        var after = ResourceStatusPlanner.Plan(
            Check(ResourceCheckState.PredownloadAvailable), null, new ResourceStaging(true, false), "3.8.0", false);
        Assert.Equal(ResourcePrimaryAction.Check, after.Action);
        Assert.Equal("3.9.0 已预下载，开服后可直接更新", after.Summary);
    }

    [Theory]
    [InlineData(ResourceTaskStatus.Running, ResourcePrimaryAction.Pause, "暂停")]
    [InlineData(ResourceTaskStatus.Paused, ResourcePrimaryAction.Resume, "继续")]
    [InlineData(ResourceTaskStatus.Failed, ResourcePrimaryAction.Resume, "继续")]
    public void 有任务时_按钮是暂停或继续(ResourceTaskStatus status, ResourcePrimaryAction action, string text)
    {
        var view = ResourceStatusPlanner.Plan(Check(ResourceCheckState.UpdateAvailable), TaskWith(status), ResourceStaging.None, "3.8.0", false);

        Assert.Equal(action, view.Action);
        Assert.Equal(text, view.ActionText);
    }

    [Fact]
    public void 正在检查()
    {
        var view = ResourceStatusPlanner.Plan(Check(ResourceCheckState.UpToDate), null, ResourceStaging.None, "3.8.0", checking: true);

        Assert.Equal("正在检查更新…", view.Summary);
    }

    [Theory]
    [InlineData(ResourceCheckState.UpToDate, false, false, ResourceStatusIcon.UpToDate)]
    [InlineData(ResourceCheckState.UpdateAvailable, false, false, ResourceStatusIcon.Update)]
    [InlineData(ResourceCheckState.UpdateAvailable, true, false, ResourceStatusIcon.Update)]
    [InlineData(ResourceCheckState.UpdateAvailable, true, true, ResourceStatusIcon.Warning)]
    [InlineData(ResourceCheckState.PredownloadAvailable, false, false, ResourceStatusIcon.Predownload)]
    [InlineData(ResourceCheckState.PredownloadAvailable, true, false, ResourceStatusIcon.UpToDate)]
    [InlineData(ResourceCheckState.GameNotFound, false, false, ResourceStatusIcon.Warning)]
    [InlineData(ResourceCheckState.BundleUnknown, false, false, ResourceStatusIcon.Warning)]
    [InlineData(ResourceCheckState.Failed, false, false, ResourceStatusIcon.Error)]
    public void 图标跟着状态变(ResourceCheckState state, bool predownloaded, bool interrupted, ResourceStatusIcon icon)
    {
        var view = ResourceStatusPlanner.Plan(Check(state), null, new ResourceStaging(predownloaded, interrupted), "3.8.0", false);

        Assert.Equal(icon, view.Icon);
    }

    [Fact]
    public void 图标_正在检查_有任务时不变()
    {
        var check = Check(ResourceCheckState.UpdateAvailable);

        Assert.Equal(ResourceStatusIcon.Checking, ResourceStatusPlanner.Plan(check, null, ResourceStaging.None, "3.8.0", true).Icon);
        Assert.Equal(
            ResourceStatusIcon.Update,
            ResourceStatusPlanner.Plan(check, TaskWith(ResourceTaskStatus.Running), ResourceStaging.None, "3.8.0", true).Icon);
    }

    [Fact]
    public void 检查失败()
    {
        var view = ResourceStatusPlanner.Plan(
            new ResourceCheckResult(ResourceCheckState.Failed, Now), null, ResourceStaging.None, "3.8.0", false);

        Assert.Equal("3.8.0", view.Title);
        Assert.Equal(ResourcePrimaryAction.Check, view.Action);
        Assert.StartsWith("检查失败", view.Summary);
    }

    [Fact]
    public void 临时目录记录_预下载和中断()
    {
        var game = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Equal(ResourceStaging.None, ResourceStaging.Read(game, "3.8.0", "3.9.0"));

            var journal = UpdateJournal.Load(DownloadDirectory.ForVersion(game, "3.9.0"), "3.8.0");
            journal.MarkDone("predownload/common");
            Assert.Equal(new ResourceStaging(true, false), ResourceStaging.Read(game, "3.8.0", "3.9.0"));

            journal.MarkDone("common/group/a.krpdiff");
            Assert.Equal(new ResourceStaging(true, true), ResourceStaging.Read(game, "3.8.0", "3.9.0"));

            // 起始版本对不上：当作没有
            Assert.Equal(ResourceStaging.None, ResourceStaging.Read(game, "3.7.1", "3.9.0"));
        }
        finally
        {
            if (Directory.Exists(game))
            {
                Directory.Delete(game, recursive: true);
            }
        }
    }
}
