using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class SharpPatchApplierTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly SharpPatchApplier _applier = new();

    public SharpPatchApplierTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "game"));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private Task ApplyAsync(string diffPath, CancellationToken token = default) =>
        _applier.ApplyAsync(Path.Combine(_root, "game"), diffPath, Path.Combine(_root, "out"), null, token);

    [Fact]
    public async Task 不是补丁文件_报合成失败()
    {
        var diff = Path.Combine(_root, "a.krpdiff");
        var data = new byte[4096];
        new Random(1).NextBytes(data);
        File.WriteAllBytes(diff, data);

        var error = await Assert.ThrowsAsync<ResourceTaskException>(() => ApplyAsync(diff));

        Assert.Equal(ResourceError.PatchFailed, error.Error);
        Assert.Equal("a.krpdiff", error.Detail);
    }

    [Fact]
    public async Task 补丁文件不存在_报合成失败()
    {
        var error = await Assert.ThrowsAsync<ResourceTaskException>(() => ApplyAsync(Path.Combine(_root, "missing.krpdiff")));

        Assert.Equal(ResourceError.PatchFailed, error.Error);
    }

    [Fact]
    public async Task 已取消_不报合成失败()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ApplyAsync(Path.Combine(_root, "a.krpdiff"), cancelled.Token));
    }
}
