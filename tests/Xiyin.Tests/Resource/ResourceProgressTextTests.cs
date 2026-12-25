using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class ResourceProgressTextTests
{
    private static ResourceProgress Progress(
        ResourceOperation operation,
        ResourceTaskStatus status,
        ResourceStage stage,
        long done = 625,
        long total = 1000) =>
        new(operation, "3.9.0", status, stage, new TransferSnapshot(done, total, null, null));

    [Fact]
    public void 没有任务_只显示名称()
    {
        Assert.Equal("汐音", ResourceProgressText.TrayTip(null));
    }

    [Theory]
    [InlineData(ResourceOperation.Update, ResourceStage.Downloading, "汐音 · 正在下载 62%")]
    [InlineData(ResourceOperation.Predownload, ResourceStage.Downloading, "汐音 · 正在预下载 62%")]
    [InlineData(ResourceOperation.Repair, ResourceStage.Downloading, "汐音 · 正在修复 62%")]
    [InlineData(ResourceOperation.Repair, ResourceStage.Verifying, "汐音 · 正在校验 62%")]
    [InlineData(ResourceOperation.Predownload, ResourceStage.Inspecting, "汐音 · 正在核对已下载部分 62%")]
    [InlineData(ResourceOperation.Update, ResourceStage.Patching, "汐音 · 正在合成 62%")]
    [InlineData(ResourceOperation.Update, ResourceStage.Recording, "汐音 · 正在写入记录 62%")]
    public void 进行中_显示阶段和百分比(ResourceOperation operation, ResourceStage stage, string expected)
    {
        Assert.Equal(expected, ResourceProgressText.TrayTip(Progress(operation, ResourceTaskStatus.Running, stage)));
    }

    [Fact]
    public void 准备阶段_不显示百分比()
    {
        var progress = Progress(ResourceOperation.Update, ResourceTaskStatus.Running, ResourceStage.Preparing, 0, 0);

        Assert.Equal("汐音 · 正在准备", ResourceProgressText.TrayTip(progress));
    }

    [Fact]
    public void 已暂停()
    {
        var progress = Progress(ResourceOperation.Update, ResourceTaskStatus.Paused, ResourceStage.Downloading);

        Assert.Equal("汐音 · 已暂停 62%", ResourceProgressText.TrayTip(progress));
    }

    [Theory]
    [InlineData(ResourceOperation.Update, "汐音 · 更新失败")]
    [InlineData(ResourceOperation.Predownload, "汐音 · 预下载失败")]
    [InlineData(ResourceOperation.Repair, "汐音 · 修复失败")]
    public void 出错(ResourceOperation operation, string expected)
    {
        Assert.Equal(expected, ResourceProgressText.TrayTip(Progress(operation, ResourceTaskStatus.Failed, ResourceStage.Downloading)));
    }

    [Fact]
    public void 已完成_只显示名称()
    {
        var progress = Progress(ResourceOperation.Update, ResourceTaskStatus.Completed, ResourceStage.Recording);

        Assert.Equal("汐音", ResourceProgressText.TrayTip(progress));
    }
}
