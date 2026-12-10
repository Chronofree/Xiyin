using Xiyin.Core.Resource;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class GameUninstallerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));
    private readonly string _game;
    private readonly string _app;
    private readonly string _data;

    public GameUninstallerTests()
    {
        _game = Path.Combine(_root, "Wuthering Waves Game");
        _app = Path.Combine(_root, "Xiyin");
        _data = Path.Combine(_app, "data");
        Write("Wuthering Waves.exe", 500);
        Write(Path.Combine("Client", "Content", "a.pak"), 1000);
        Write(Path.Combine("Client", "Saved", "ScreenShot", "1.png"), 200);
        Write(Path.Combine("Client", "Saved", "Config", "Engine.ini"), 10);
        Directory.CreateDirectory(_data);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private void Write(string relative, int size)
    {
        var path = Path.Combine(_game, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
    }

    private UninstallBlock Check(string? app = null, bool game = false, bool launcher = false, bool task = false, string? directory = null) =>
        GameUninstaller.Check(directory ?? _game, app ?? _app, _data, game, launcher, task);

    [Fact]
    public void 检查_顺序和各种情况()
    {
        Assert.Equal(UninstallBlock.None, Check());
        Assert.Equal(UninstallBlock.NotGameDirectory, Check(directory: _root));
        Assert.Equal(UninstallBlock.ContainsXiyin, Check(app: Path.Combine(_game, "Tools", "Xiyin")));
        Assert.Equal(UninstallBlock.GameRunning, Check(game: true, launcher: true));
        Assert.Equal(UninstallBlock.LauncherRunning, Check(launcher: true, task: true));
        Assert.Equal(UninstallBlock.TaskRunning, Check(task: true));
    }

    [Fact]
    public void 名字相近的文件夹不算在里面()
    {
        Assert.False(GameUninstaller.IsInside(_game + " Backup", _game));
        Assert.True(GameUninstaller.IsInside(Path.Combine(_game, "Client"), _game));
        Assert.True(GameUninstaller.IsInside(_game, _game));
    }

    [Fact]
    public void 保留Saved_其他都删掉()
    {
        Assert.Equal(1500, GameUninstaller.Measure(_game, keepSaved: true));

        var result = GameUninstaller.Uninstall(_game, keepSaved: true);

        Assert.Equal(new UninstallResult(1500, 0), result);
        Assert.False(File.Exists(Path.Combine(_game, "Wuthering Waves.exe")));
        Assert.False(Directory.Exists(Path.Combine(_game, "Client", "Content")));
        Assert.True(File.Exists(Path.Combine(_game, "Client", "Saved", "ScreenShot", "1.png")));
        Assert.True(File.Exists(Path.Combine(_game, "Client", "Saved", "Config", "Engine.ini")));
    }

    [Fact]
    public void 不保留Saved_整个文件夹删掉()
    {
        var result = GameUninstaller.Uninstall(_game, keepSaved: false);

        Assert.Equal(new UninstallResult(1710, 0), result);
        Assert.False(Directory.Exists(_game));
    }

    [Fact]
    public void 正在使用的文件跳过_其他照删()
    {
        var busy = Path.Combine(_game, "Client", "Content", "a.pak");
        UninstallResult result;
        using (new FileStream(busy, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = GameUninstaller.Uninstall(_game, keepSaved: true);
        }

        Assert.Equal(new UninstallResult(500, 1), result);
        Assert.True(File.Exists(busy));
    }

    [Fact]
    public void 卸载后清掉游戏目录和同一目录的安装请求()
    {
        var settings = new InMemorySettingStore();
        settings.Set(SettingKeys.GameDirectory, _game);
        settings.Set(SettingKeys.GameInstallInfo, "{}");
        var requests = new GameInstallRequests(settings);
        requests.Set(new GameInstallRequest(_game, ["HD"]));
        var service = new GameUninstallService(
            settings, requests, new FakeGameProcessMonitor(), new FakeOfficialLauncherMonitor(),
            new DataPaths(_app, Path.Combine(_root, "fallback")), _app);

        Assert.Equal(UninstallBlock.None, service.Check(_game, taskRunning: false));
        service.Uninstall(_game, keepSaved: true);

        Assert.Equal("", settings.Get(SettingKeys.GameDirectory));
        Assert.Equal("", settings.Get(SettingKeys.GameInstallInfo));
        Assert.Null(requests.Get());
    }

    [Fact]
    public void 提示文字()
    {
        Assert.Null(UninstallText.Blocked(UninstallBlock.None));
        Assert.Contains("退出游戏", UninstallText.Blocked(UninstallBlock.GameRunning)!);
        Assert.Equal("游戏已卸载", UninstallText.Finished(new UninstallResult(1024, 0)).Title);
        Assert.Contains("1 个文件", UninstallText.Finished(new UninstallResult(1024, 1)).Text);
    }
}
