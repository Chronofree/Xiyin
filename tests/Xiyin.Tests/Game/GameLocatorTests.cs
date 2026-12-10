using Xiyin.Core.Game;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Game;

public sealed class GameLocatorTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    public GameLocatorTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string CreateGame(string name)
    {
        var root = Path.Combine(_root, name);
        var game = Path.Combine(root, GameDirectory.GameFolderName);
        Directory.CreateDirectory(Path.Combine(game, "Client"));
        File.WriteAllText(Path.Combine(game, GameDirectory.StartExeName), "");
        return game;
    }

    [Fact]
    public void 已保存的目录有效_直接返回_不查注册表()
    {
        var game = CreateGame("saved");
        var settings = new InMemorySettingStore();
        settings.Set(SettingKeys.GameDirectory, game);
        var registry = new FakeUninstallRegistry();

        var result = new GameLocator(settings, registry, new FakeGameProcessMonitor()).Locate();

        Assert.Equal(game, result);
        Assert.False(registry.WasCalled);
    }

    [Fact]
    public void 已保存的目录失效_改查注册表_并保存新结果()
    {
        var game = CreateGame("from-registry");
        var settings = new InMemorySettingStore();
        settings.Set(SettingKeys.GameDirectory, Path.Combine(_root, "已经被删掉的目录"));
        var root = Path.GetDirectoryName(game)!;
        var registry = new FakeUninstallRegistry(
            new UninstallEntry("鸣潮", "", Path.Combine(root, "launcher.exe"), null));

                var result = new GameLocator(settings, registry, new FakeGameProcessMonitor()).Locate();

        Assert.Equal(game, result);
        Assert.Equal(game, settings.Get(SettingKeys.GameDirectory));
    }

    [Fact]
    public void 什么都找不到_返回null()
    {
        var result = new GameLocator(new InMemorySettingStore(), new FakeUninstallRegistry(), new FakeGameProcessMonitor()).Locate();
        Assert.Null(result);
    }

    [Fact]
    public void 用户选了启动器根目录_保存的是里面的游戏目录()
    {
        var game = CreateGame("manual");
        var settings = new InMemorySettingStore();

        var result = new GameLocator(settings, new FakeUninstallRegistry(), new FakeGameProcessMonitor())
            .SetFromUserSelection(Path.GetDirectoryName(game)!);

        Assert.Equal(game, result);
        Assert.Equal(game, settings.Get(SettingKeys.GameDirectory));
    }

    [Fact]
    public void 用户选了无关目录_不保存_返回null()
    {
        var settings = new InMemorySettingStore();

        var result = new GameLocator(settings, new FakeUninstallRegistry(), new FakeGameProcessMonitor()).SetFromUserSelection(_root);

        Assert.Null(result);
        Assert.Null(settings.Get(SettingKeys.GameDirectory));
    }

    [Fact]
    public void 设置和注册表都没有_游戏正在运行_从进程反查目录()
    {
        var game = CreateGame("running");
        var settings = new InMemorySettingStore();
        var monitor = new FakeGameProcessMonitor(isRunning: true, runningDirectory: game);

        var result = new GameLocator(settings, new FakeUninstallRegistry(), monitor).Locate();

        Assert.Equal(game, result);
        Assert.Equal(game, settings.Get(SettingKeys.GameDirectory));
    }
}