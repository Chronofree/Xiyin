using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Xiyin.Core.AppUpdate;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.AppUpdate;

public sealed class AppUpdateInstallerTests : IDisposable
{
    private const string Url = "https://example.com/Xiyin-v0.6.0-win-x64.zip";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly string _app;

    public AppUpdateInstallerTests()
    {
        _app = Path.Combine(_root, "Xiyin");
        Directory.CreateDirectory(_app);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string AppFile(string relative) => Path.Combine(_app, relative);

    private void WriteApp(string relative, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(AppFile(relative))!);
        File.WriteAllText(AppFile(relative), text);
    }

    private string Zip(params (string Name, string Text)[] entries)
    {
        var path = Path.Combine(_root, Guid.NewGuid().ToString("N") + ".zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in entries)
        {
            using var stream = zip.CreateEntry(name).Open();
            stream.Write(Encoding.UTF8.GetBytes(text));
        }

        return path;
    }

    // ===== 解压 =====

    [Fact]
    public void 解压_去掉外层文件夹_跳过data()
    {
        var zip = Zip(
            ("Xiyin-v0.6.0/Xiyin.exe", "新程序"),
            ("Xiyin-v0.6.0/Assets/AppIcon.png", "新图标"),
            ("Xiyin-v0.6.0/data/data.db", "不该有"));

        var staging = AppUpdateInstaller.Stage(zip, _app);

        Assert.Equal(AppUpdateInstaller.StagingOf(_app), staging);
        Assert.Equal("新程序", File.ReadAllText(Path.Combine(staging, "Xiyin.exe")));
        Assert.True(File.Exists(Path.Combine(staging, "Assets", "AppIcon.png")));
        Assert.False(Directory.Exists(Path.Combine(staging, "data")));
    }

    [Fact]
    public void 解压_没有外层文件夹也可以()
    {
        var staging = AppUpdateInstaller.Stage(Zip(("Xiyin.exe", "新程序"), ("a.dll", "库")), _app);

        Assert.True(File.Exists(Path.Combine(staging, "a.dll")));
    }

    [Fact]
    public void 解压_没有程序或路径越界时拒绝()
    {
        var missing = Assert.Throws<AppUpdateException>(() => AppUpdateInstaller.Stage(Zip(("a.dll", "库")), _app));
        Assert.Equal(AppUpdateError.InvalidPackage, missing.Error);

        var escape = Assert.Throws<AppUpdateException>(() =>
            AppUpdateInstaller.Stage(Zip(("Xiyin.exe", "新程序"), ("../evil.txt", "坏")), _app));
        Assert.Equal(AppUpdateError.InvalidPackage, escape.Error);
        Assert.False(File.Exists(Path.Combine(_root, "evil.txt")));
    }

    // ===== 替换 =====

    [Fact]
    public void 替换_新文件覆盖旧文件_data和多出来的旧文件不动()
    {
        WriteApp("Xiyin.exe", "旧程序");
        WriteApp("old-only.dll", "旧版本才有");
        WriteApp(Path.Combine("data", "data.db"), "数据");
        var staging = AppUpdateInstaller.Stage(Zip(("Xiyin.exe", "新程序"), ("Assets/AppIcon.png", "新图标")), _app);

        AppUpdateInstaller.Apply(_app, staging);

        Assert.Equal("新程序", File.ReadAllText(AppFile("Xiyin.exe")));
        Assert.Equal("新图标", File.ReadAllText(AppFile(Path.Combine("Assets", "AppIcon.png"))));
        Assert.Equal("旧版本才有", File.ReadAllText(AppFile("old-only.dll")));
        Assert.Equal("数据", File.ReadAllText(AppFile(Path.Combine("data", "data.db"))));
        Assert.Equal("旧程序", File.ReadAllText(Path.Combine(_app, AppUpdateInstaller.OldFolder, "Xiyin.exe")));

        AppUpdateInstaller.Cleanup(_app);
        Assert.False(Directory.Exists(Path.Combine(_app, AppUpdateInstaller.OldFolder)));
        Assert.False(Directory.Exists(staging));
    }

    [Fact]
    public void 替换后_不再需要的旧文件移到old()
    {
        WriteApp("Xiyin.exe", "旧程序");
        WriteApp("onnxruntime.dll", "不再需要");
        WriteApp("DirectML.dll", "新版本又带上");
        var staging = AppUpdateInstaller.Stage(Zip(("Xiyin.exe", "新程序"), ("DirectML.dll", "新库")), _app);

        AppUpdateInstaller.Apply(_app, staging);

        Assert.False(File.Exists(AppFile("onnxruntime.dll")));
        Assert.True(File.Exists(Path.Combine(_app, AppUpdateInstaller.OldFolder, "onnxruntime.dll")));
        Assert.Equal("新库", File.ReadAllText(AppFile("DirectML.dll")));
    }

    [Fact]
    public void 不再需要的旧文件被占用_跳过_更新照常完成()
    {
        WriteApp("Xiyin.exe", "旧程序");
        WriteApp("onnxruntime.dll", "被占用");
        WriteApp("DirectML.dll", "没被占用");
        var staging = AppUpdateInstaller.Stage(Zip(("Xiyin.exe", "新程序")), _app);

        using (new FileStream(AppFile("onnxruntime.dll"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            AppUpdateInstaller.Apply(_app, staging);
        }

        Assert.Equal("新程序", File.ReadAllText(AppFile("Xiyin.exe")));
        Assert.True(File.Exists(AppFile("onnxruntime.dll")));
        Assert.False(File.Exists(AppFile("DirectML.dll")));
    }

    [Fact]
    public void 替换失败_旧文件全部移回()
    {
        WriteApp("Xiyin.exe", "旧程序");
        WriteApp("b.dll", "旧库");
        var staging = AppUpdateInstaller.Stage(Zip(("Xiyin.exe", "新程序"), ("b.dll", "新库"), ("c.dll", "新增")), _app);

        AppUpdateException error;
        using (new FileStream(AppFile("b.dll"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            error = Assert.Throws<AppUpdateException>(() => AppUpdateInstaller.Apply(_app, staging));
        }

        Assert.Equal(AppUpdateError.ApplyFailed, error.Error);
        Assert.Equal("旧程序", File.ReadAllText(AppFile("Xiyin.exe")));
        Assert.Equal("旧库", File.ReadAllText(AppFile("b.dll")));
        Assert.False(File.Exists(AppFile("c.dll")));
    }

    [Fact]
    public void 保留的文件夹名()
    {
        Assert.True(AppUpdateInstaller.IsReserved("data/data.db"));
        Assert.True(AppUpdateInstaller.IsReserved(@"_old\Xiyin.exe"));
        Assert.True(AppUpdateInstaller.IsReserved("_update/Xiyin.exe"));
        Assert.False(AppUpdateInstaller.IsReserved("database.dll"));
        Assert.False(AppUpdateInstaller.IsReserved("Assets/data.png"));
    }

    // ===== 下载 =====

    private static (AppAsset Asset, byte[] Data) Package(int size = 300_000)
    {
        var data = new byte[size];
        new Random(7).NextBytes(data);
        var hash = Convert.ToHexStringLower(SHA256.HashData(data));
        return (new AppAsset("Xiyin-v0.6.0-win-x64.zip", size, Url, hash), data);
    }

    [Fact]
    public async Task 下载并核对()
    {
        var (asset, data) = Package();
        var server = new FakeFileServer { Files = { [Url] = data } };
        var reported = new List<long>();

        var path = await new AppPackageDownloader(new HttpClient(server))
            .DownloadAsync(asset, Path.Combine(_root, "dl"), new Inline(reported), default);

        Assert.Equal(data, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + AppPackageDownloader.PartSuffix));
        Assert.Equal(data.Length, reported[^1]);
    }

    [Fact]
    public async Task 断点续传_只请求剩下的部分()
    {
        var (asset, data) = Package();
        var directory = Path.Combine(_root, "dl");
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, asset.Name + AppPackageDownloader.PartSuffix), data[..1000]);
        var server = new FakeFileServer { Files = { [Url] = data } };

        var path = await new AppPackageDownloader(new HttpClient(server)).DownloadAsync(asset, directory, null, default);

        Assert.Equal(data, File.ReadAllBytes(path));
        Assert.Equal(1000, Assert.Single(server.Requests).Range!.Ranges.Single().From);
    }

    [Fact]
    public async Task 已下载好的不再请求()
    {
        var (asset, data) = Package();
        var directory = Path.Combine(_root, "dl");
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, asset.Name), data);
        var server = new FakeFileServer();

        await new AppPackageDownloader(new HttpClient(server)).DownloadAsync(asset, directory, null, default);

        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task 内容不对时删除并报错()
    {
        var (asset, data) = Package();
        var server = new FakeFileServer { Files = { [Url] = data }, Tamper = d => d.Select(b => (byte)(b ^ 1)).ToArray() };
        var directory = Path.Combine(_root, "dl");

        var error = await Assert.ThrowsAsync<AppUpdateException>(() =>
            new AppPackageDownloader(new HttpClient(server)).DownloadAsync(asset, directory, null, default));

        Assert.Equal(AppUpdateError.Corrupt, error.Error);
        Assert.Empty(Directory.GetFiles(directory));
    }

    [Fact]
    public async Task 没有校验值或服务器出错()
    {
        var (asset, _) = Package();
        var downloader = new AppPackageDownloader(new HttpClient(new FakeFileServer()));

        var noHash = await Assert.ThrowsAsync<AppUpdateException>(() =>
            downloader.DownloadAsync(asset with { Sha256 = null }, Path.Combine(_root, "dl"), null, default));
        Assert.Equal(AppUpdateError.NoChecksum, noHash.Error);

        var missing = await Assert.ThrowsAsync<AppUpdateException>(() =>
            downloader.DownloadAsync(asset, Path.Combine(_root, "dl"), null, default));
        Assert.Equal(AppUpdateError.Network, missing.Error);
    }

    // 同步报告进度，测试里不用等
    private sealed class Inline(List<long> values) : IProgress<long>
    {
        public void Report(long value) => values.Add(value);
    }
}
