using SharpHPatchZ;

namespace Xiyin.Core.Resource;

// 用 SharpHPatchZ（MIT，https://github.com/CollapseLauncher/SharpHDiffPatch.Core）合成官方补丁：
// 官方补丁是改版的 HDiff19 目录补丁，按游戏目录下的相对路径读取旧文件
public sealed class SharpPatchApplier : IPatchApplier
{
    private static readonly InitializeOptions KuroOptions = new() { IsKuroGamesHDiff = true };

    public Task ApplyAsync(
        string sourceDirectory,
        string diffPath,
        string outputDirectory,
        Action<long>? onWritten,
        CancellationToken cancellationToken) =>
        Task.Run(() => Apply(sourceDirectory, diffPath, outputDirectory, onWritten, cancellationToken), cancellationToken);

    private static void Apply(
        string sourceDirectory,
        string diffPath,
        string outputDirectory,
        Action<long>? onWritten,
        CancellationToken token)
    {
        var name = Path.GetFileName(diffPath);
        Directory.CreateDirectory(outputDirectory);

        PatchResult result;
        try
        {
            using var info = HPatch.CreateInstance(diffPath, KuroOptions);
            result = HPatch.Patch(
                info,
                diffPath,
                sourceDirectory,
                outputDirectory,
                PatchOptions.Default,
                onWritten is null ? null : (ProcessedBytesCallback)((_, _, written) => onWritten(written)),
                token);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw new ResourceTaskException(ResourceError.PatchFailed, name, e);
        }

        if (result)
        {
            return;
        }

        token.ThrowIfCancellationRequested();
        throw new ResourceTaskException(ResourceError.PatchFailed, name, result.Exception);
    }
}
