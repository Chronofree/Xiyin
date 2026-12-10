using Xiyin.Core.Screenshot;
using Xiyin.Tests.Fakes;
using static Xiyin.Tests.Screenshot.ScreenshotSamples;

namespace Xiyin.Tests.Screenshot;

public sealed class ScreenshotScannerTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private string Folder => ScreenshotFolder.For(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string Write(string name, DateTime? lastWriteUtc = null)
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, name);
        File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
        if (lastWriteUtc is { } time)
        {
            File.SetLastWriteTimeUtc(path, time);
        }

        return path;
    }

    [Fact]
    public void 截图文件夹在游戏目录的Client_Saved_ScreenShot()
    {
        Assert.Equal(Path.Combine(@"E:\Game", "Client", "Saved", "ScreenShot"), ScreenshotFolder.For(@"E:\Game"));
    }

    [Fact]
    public void 找不到游戏目录()
    {
        var scanner = new ScreenshotScanner(new FakeGameLocator(null), new ManualTimeProvider(DateTimeOffset.UnixEpoch));

        var result = scanner.Scan();

        Assert.Equal(ScreenshotScanStatus.NoGameDirectory, result.Status);
        Assert.Empty(result.Items);
    }

    [Fact]
    public void 截图文件夹不存在()
    {
        var scanner = new ScreenshotScanner(new FakeGameLocator(_root), new ManualTimeProvider(DateTimeOffset.UnixEpoch));

        var result = scanner.Scan();

        Assert.Equal(ScreenshotScanStatus.NoFolder, result.Status);
        Assert.Equal(Folder, result.Folder);
        Assert.Empty(result.Items);
    }

    [Fact]
    public void 文件名是本地时间_按时区换算()
    {
        Write("20261005171209.png");
        var time = new ManualTimeProvider(DateTimeOffset.UnixEpoch) { Zone = Zone };
        var scanner = new ScreenshotScanner(new FakeGameLocator(_root), time);

        var item = Assert.Single(scanner.Scan().Items);

        Assert.Equal(new DateTimeOffset(2026, 10, 5, 17, 12, 9, China), item.TakenAt);
        Assert.Equal(3, item.Length);
        Assert.Equal("20261005171209.png", item.FileName);
    }

    [Fact]
    public void 文件名不是时间_用修改时间()
    {
        var modified = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        Write("截图.png", modified);

        var item = Assert.Single(ScreenshotScanner.ScanFolder(Folder, Zone).Items);

        Assert.Equal(new DateTimeOffset(modified), item.TakenAt);
    }

    [Fact]
    public void 只认图片_扩展名不分大小写_不看子文件夹()
    {
        Write("20261005171209.PNG");
        Write("20261005171210.jpg");
        Write("说明.txt");
        Directory.CreateDirectory(Path.Combine(Folder, "子文件夹"));
        File.WriteAllBytes(Path.Combine(Folder, "子文件夹", "20261005171211.png"), new byte[] { 1 });

        var names = ScreenshotScanner.ScanFolder(Folder, Zone).Items.Select(i => i.FileName).ToList();

        Assert.Equal(new[] { "20261005171210.jpg", "20261005171209.PNG" }, names);
    }

    [Fact]
    public void 从新到旧_时间相同按文件名倒序()
    {
        var same = new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc);
        Write("20261005171209.png");
        Write("20261119203100.png");
        Write("a.png", same);
        Write("b.png", same);

        var names = ScreenshotScanner.ScanFolder(Folder, Zone).Items.Select(i => i.FileName).ToList();

        Assert.Equal(new[] { "20261119203100.png", "b.png", "a.png", "20261005171209.png" }, names);
    }

    [Fact]
    public void 扫描不修改截图文件()
    {
        var path = Write("20261005171209.png");
        var before = File.ReadAllBytes(path);
        var modified = File.GetLastWriteTimeUtc(path);

        ScreenshotScanner.ScanFolder(Folder, Zone);

        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal(modified, File.GetLastWriteTimeUtc(path));
    }
}