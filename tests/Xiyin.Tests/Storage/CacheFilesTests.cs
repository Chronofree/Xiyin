using Xiyin.Core.Storage;

namespace Xiyin.Tests.Storage;

public sealed class CacheFilesTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 4, 0, 0, TimeSpan.Zero);

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    public CacheFilesTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string Write(DateTimeOffset lastUsed)
    {
        var path = Path.Combine(_directory, "a.png");
        File.WriteAllText(path, "x");
        File.SetLastWriteTimeUtc(path, lastUsed.UtcDateTime);
        return path;
    }

    [Fact]
    public void 记录使用时间_超过一天才更新()
    {
        var path = Write(Now.AddDays(-2));

        CacheFiles.MarkUsed(path, Now);
        Assert.Equal(Now.UtcDateTime, File.GetLastWriteTimeUtc(path));

        CacheFiles.MarkUsed(path, Now.AddHours(23));
        Assert.Equal(Now.UtcDateTime, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public void 文件不存在时记录_不报错()
    {
        var path = Path.Combine(_directory, "missing.png");

        CacheFiles.MarkUsed(path, Now);

        Assert.False(File.Exists(path));
    }
}
