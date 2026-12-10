namespace Xiyin.Core.Resource;

public interface IPatchApplier
{
    // 用 sourceDirectory 里的旧文件和 diffPath 合成新文件，写到空的 outputDirectory；onWritten 报告写出的字节数
    Task ApplyAsync(
        string sourceDirectory,
        string diffPath,
        string outputDirectory,
        Action<long>? onWritten,
        CancellationToken cancellationToken);
}

// 一律失败：更新时每一组都改为下载完整的新文件（测试用）
public sealed class UnavailablePatchApplier : IPatchApplier
{
    public Task ApplyAsync(
        string sourceDirectory,
        string diffPath,
        string outputDirectory,
        Action<long>? onWritten,
        CancellationToken cancellationToken) =>
        Task.FromException(new ResourceTaskException(ResourceError.PatchFailed, Path.GetFileName(diffPath)));
}
