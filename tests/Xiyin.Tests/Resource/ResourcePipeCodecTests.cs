using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class ResourcePipeCodecTests
{
    [Fact]
    public void 开始指令_来回转换不变()
    {
        var command = new ResourceCommand(ResourceCommandKind.Start, 7, ResourceOperation.Predownload, "3.9.0");

        var line = ResourcePipeCodec.Write(command);

        Assert.Equal("""{"type":"start","id":7,"operation":"predownload","target":"3.9.0"}""", line);
        Assert.Equal(command, ResourcePipeCodec.ParseCommand(line));
    }

    [Theory]
    [InlineData(ResourceCommandKind.Pause)]
    [InlineData(ResourceCommandKind.Resume)]
    [InlineData(ResourceCommandKind.Cancel)]
    [InlineData(ResourceCommandKind.Settings)]
    public void 其他指令_来回转换不变(ResourceCommandKind kind)
    {
        var command = new ResourceCommand(kind, 3);

        Assert.Equal(command, ResourcePipeCodec.ParseCommand(ResourcePipeCodec.Write(command)));
    }

    [Theory]
    [InlineData("不是 JSON")]
    [InlineData("""{"type":"launch"}""")]
    [InlineData("""{"type":"start"}""")]
    [InlineData("""{"type":"start","operation":"5"}""")]
    [InlineData("""{"type":"5"}""")]
    public void 看不懂的指令_返回null(string line)
    {
        Assert.Null(ResourcePipeCodec.ParseCommand(line));
    }

    [Fact]
    public void 进度_来回转换不变()
    {
        var progress = new ResourceProgress(
            ResourceOperation.Update,
            "3.9.0",
            ResourceTaskStatus.Failed,
            ResourceStage.Downloading,
            new TransferSnapshot(600, 1000, 2.5e7, TimeSpan.FromSeconds(16)),
            ResourceError.DiskFull,
            "123456",
            2);

        var parsed = ResourcePipeCodec.ParseServerMessage(ResourcePipeCodec.Write(new ResourceProgressMessage(progress)));

        Assert.Equal(new ResourceProgressMessage(progress), parsed);
    }

    [Fact]
    public void 进度_没有速度和剩余时间()
    {
        var progress = new ResourceProgress(
            ResourceOperation.Repair, null, ResourceTaskStatus.Running, ResourceStage.Preparing, new TransferSnapshot(0, 0, null, null));

        var parsed = ResourcePipeCodec.ParseServerMessage(ResourcePipeCodec.Write(new ResourceProgressMessage(progress)));

        Assert.Equal(new ResourceProgressMessage(progress), parsed);
    }

    [Fact]
    public void 没有任务和回复_来回转换不变()
    {
        Assert.Equal(
            new ResourceProgressMessage(null),
            ResourcePipeCodec.ParseServerMessage(ResourcePipeCodec.Write(new ResourceProgressMessage(null))));
        Assert.Equal(
            new ResourceReplyMessage(9, false),
            ResourcePipeCodec.ParseServerMessage(ResourcePipeCodec.Write(new ResourceReplyMessage(9, false))));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"type":"reply","id":1}""")]
    [InlineData("""{"type":"progress","task":{"operation":"update"}}""")]
    [InlineData("""{"type":"hello"}""")]
    public void 看不懂的消息_返回null(string line)
    {
        Assert.Null(ResourcePipeCodec.ParseServerMessage(line));
    }
}
