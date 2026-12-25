using Xiyin.Core.Game;
using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class ResourceTextTests
{
    private const long Mb = 1024 * 1024;
    private const long Gb = 1024 * Mb;

    private static ResourceProgress Progress(
        ResourceOperation operation = ResourceOperation.Update,
        ResourceTaskStatus status = ResourceTaskStatus.Running,
        ResourceStage stage = ResourceStage.Downloading,
        double? speed = 23.5 * Mb,
        TimeSpan? remaining = null,
        ResourceError error = ResourceError.None,
        string? detail = null,
        int? affected = null) =>
        new(operation, "3.9.0", status, stage,
            new TransferSnapshot(62 * Gb, 100 * Gb, speed, remaining ?? TimeSpan.FromMinutes(3.5)),
            error, detail, affected);

    [Theory]
    [InlineData(500L, "1 KB")]
    [InlineData(820 * Mb, "820 MB")]
    [InlineData(14 * Gb + 105 * Mb, "14.1 GB")]
    public void 大小(long bytes, string expected)
    {
        Assert.Equal(expected, ResourceText.Size(bytes));
    }

    [Theory]
    [InlineData(23.5 * Mb, "23.5 MB/s")]
    [InlineData(512 * 1024.0, "512 KB/s")]
    public void 速度(double bytesPerSecond, string expected)
    {
        Assert.Equal(expected, ResourceText.Speed(bytesPerSecond));
    }

    [Theory]
    [InlineData(30, "不到 1 分钟")]
    [InlineData(210, "约 4 分钟")]
    [InlineData(3600, "约 1 小时")]
    [InlineData(3900, "约 1 小时 5 分钟")]
    public void 剩余时间(int seconds, string expected)
    {
        Assert.Equal(expected, ResourceText.Remaining(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void 主页_下载中显示版本百分比速度和剩余时间()
    {
        Assert.Equal("正在下载 3.9.0 · 62% · 23.5 MB/s · 约 4 分钟", ResourceText.HomeLine(Progress()));
    }

    [Fact]
    public void 主页_合成中没有速度()
    {
        Assert.Equal("正在合成 3.9.0 · 62%", ResourceText.HomeLine(Progress(stage: ResourceStage.Patching)));
    }

    [Fact]
    public void 主页_修复不显示版本()
    {
        Assert.Equal("正在校验 · 62%", ResourceText.HomeLine(Progress(ResourceOperation.Repair, stage: ResourceStage.Verifying)));
    }

    [Fact]
    public void 主页_暂停和出错()
    {
        Assert.Equal("已暂停 · 62%", ResourceText.HomeLine(Progress(status: ResourceTaskStatus.Paused)));
        Assert.Equal(
            "更新失败：网络连接失败",
            ResourceText.HomeLine(Progress(status: ResourceTaskStatus.Failed, error: ResourceError.Network)));
    }

    [Fact]
    public void 任务卡_已完成和总量()
    {
        Assert.Equal("62.0 GB / 100.0 GB · 下载 23.5 MB/s · 约 4 分钟", ResourceText.Detail(Progress()));
        Assert.Equal("62.0 GB / 100.0 GB", ResourceText.Detail(Progress(status: ResourceTaskStatus.Paused)));
    }

    [Fact]
    public void 磁盘不足_显示需要的空间()
    {
        Assert.Equal("磁盘空间不足，需要约 42.0 GB", ResourceText.Error(ResourceError.DiskFull, (42 * Gb).ToString()));
        Assert.Equal("磁盘空间不足", ResourceText.Error(ResourceError.DiskFull, "Client/a.pak"));
    }

    [Fact]
    public void 完成提示()
    {
        Assert.Equal(
            new Notice(NoticeKind.Success, "已更新到 3.9.0", ""),
            ResourceText.Finished(Progress(status: ResourceTaskStatus.Completed)));
        Assert.Equal(
            "发现 3 个文件有问题，已修复",
            ResourceText.Finished(Progress(ResourceOperation.Repair, ResourceTaskStatus.Completed, affected: 3))!.Text);
        Assert.Equal(
            "所有文件均正常",
            ResourceText.Finished(Progress(ResourceOperation.Repair, ResourceTaskStatus.Completed, affected: 0))!.Text);
        Assert.Equal(NoticeKind.Error, ResourceText.Finished(Progress(status: ResourceTaskStatus.Failed))!.Kind);
        Assert.Null(ResourceText.Finished(Progress()));
    }

    [Theory]
    [InlineData(ResourceStage.Patching)]
    [InlineData(ResourceStage.Replacing)]
    public void 任务卡_合成和替换时显示写入速度(ResourceStage stage)
    {
        Assert.Equal("62.0 GB / 100.0 GB · 写入 23.5 MB/s · 约 4 分钟", ResourceText.Detail(Progress(stage: stage)));
    }

    [Theory]
    [InlineData(ResourceCheckState.UpToDate, false, false, "")]
    [InlineData(ResourceCheckState.UpdateAvailable, true, true, " · 本次检查失败，稍后自动重试")]
    [InlineData(ResourceCheckState.UpdateAvailable, true, false, " · 最近一次检查失败")]
    [InlineData(ResourceCheckState.Failed, true, true, "")]
    public void 检查时间_沿用上次结果时说明失败(ResourceCheckState state, bool lastFailed, bool retrying, string suffix)
    {
        var now = new DateTimeOffset(2026, 12, 24, 15, 0, 0, TimeSpan.Zero);
        var last = new ResourceCheckResult(state, now.AddMinutes(-20));

        Assert.Equal(ResourceText.CheckedAt(last.CheckedAt, now) + suffix, ResourceText.CheckNote(last, lastFailed, retrying, now));
    }

    [Fact]
    public void 取消任务的说明()
    {
        const long size = 12L * 1024 * 1024 * 1024;
        Assert.Equal(
            "已下载的 12.0 GB 会在 10 分钟后删除，退出汐音时也会删除。\n删除前可继续下载，无需重新开始。",
            ResourceText.CancelNote(new StagedDownload("x", false), size));
        Assert.StartsWith("已下载的文件会在", ResourceText.CancelNote(new StagedDownload("x", false), 0));
        Assert.Contains("会保留", ResourceText.CancelNote(new StagedDownload("x", true), size));
        Assert.StartsWith("暂无", ResourceText.CancelNote(null, 0));
    }

    [Fact]
    public void 取消后的提示_写出删除时间()
    {
        var due = new DateTimeOffset(new DateTime(2026, 12, 25, 2, 38, 0, DateTimeKind.Local));
        var pending = new PendingDiscard(ResourceOperation.Update, "4.0.0", "x", 0, due);

        Assert.Equal("已下载的文件将在 02:38 删除。", ResourceText.DiscardNote(pending));
    }

    [Fact]
    public void 还没检查过_不显示检查时间()
    {
        Assert.Equal("", ResourceText.CheckNote(null, lastFailed: false, retrying: false, DateTimeOffset.UnixEpoch));
    }
}
