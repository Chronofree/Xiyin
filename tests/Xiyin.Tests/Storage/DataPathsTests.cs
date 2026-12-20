using Xiyin.Core.Storage;

namespace Xiyin.Tests.Storage;

public sealed class DataPathsTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    public DataPathsTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void 程序目录可写_使用程序旁边的data文件夹()
    {
        var app = Path.Combine(_root, "app");
        Directory.CreateDirectory(app);

        var paths = new DataPaths(app, Path.Combine(_root, "fallback"));

        Assert.Equal(Path.Combine(app, "data"), paths.DataDirectory);
    }

    [Fact]
    public void 程序目录不可写_退回到备用目录()
    {
        // 用一个“文件”冒充程序目录：在文件下面建 data 文件夹一定会失败
        var app = Path.Combine(_root, "app.txt");
        File.WriteAllText(app, "");
        var fallback = Path.Combine(_root, "fallback");

        var paths = new DataPaths(app, fallback);

        Assert.Equal(fallback, paths.DataDirectory);
        Assert.True(Directory.Exists(fallback));
    }

    [Fact]
    public void 截图缩略图缓存在data的cache里()
    {
        var app = Path.Combine(_root, "app");
        Directory.CreateDirectory(app);

        var paths = new DataPaths(app, Path.Combine(_root, "fallback"));

        Assert.Equal(Path.Combine(app, "data", "cache", "screenshot-thumb"), paths.ScreenshotThumbnailDirectory);
    }

    [Fact]
    public void 日志在data的logs里()
    {
        var app = Path.Combine(_root, "app");
        Directory.CreateDirectory(app);

        var paths = new DataPaths(app, Path.Combine(_root, "fallback"));

        Assert.Equal(Path.Combine(app, "data", "logs"), paths.LogDirectory);
    }
}