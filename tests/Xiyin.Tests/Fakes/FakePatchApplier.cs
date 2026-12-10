using Xiyin.Core.Resource;

namespace Xiyin.Tests.Fakes;

// 假的合成：按补丁文件名写出预先给定的新文件
public sealed class FakePatchApplier : IPatchApplier
{
    // 补丁文件名 → (相对路径, 内容)
    public Dictionary<string, Dictionary<string, byte[]>> Outputs { get; } = [];

    public List<string> Calls { get; } = [];

    public bool Fail { get; set; }

    public Task ApplyAsync(
        string sourceDirectory,
        string diffPath,
        string outputDirectory,
        Action<long>? onWritten,
        CancellationToken cancellationToken)
    {
        var name = Path.GetFileName(diffPath);
        Calls.Add(name);
        if (Fail)
        {
            throw new ResourceTaskException(ResourceError.PatchFailed, name);
        }

        foreach (var (dest, data) in Outputs[name])
        {
            var path = ResourcePaths.Resolve(outputDirectory, dest);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, data);
            onWritten?.Invoke(data.Length);
        }

        return Task.CompletedTask;
    }
}
