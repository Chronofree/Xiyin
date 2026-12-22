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
            "更新出错：网络连接失败",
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
            "文件都正常",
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
}
