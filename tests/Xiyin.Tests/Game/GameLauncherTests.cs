using System.ComponentModel;
using Xiyin.Core.Game;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Game;

public sealed class GameLauncherTests : IDisposable
{
    private const string GameDir = @"E:\Wuthering Waves\Wuthering Waves Game";
    private static readonly ResourceBundle Uhd = new("UHD", "uhd");
    private static readonly ResourceBundle Hd = new("HD", "hd");

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static GameLauncher Create(
        string? gameDir = GameDir,
        FakeProcessRunner? runner = null,
        bool running = false,
        ResourceBundle[]? bundles = null)
    {
        var locator = new FakeGameLocator(gameDir);
        var settings = new InMemorySettingStore();
        var installs = new GameInstallStore(locator, settings, new FakeResourceBundleReader(bundles ?? [Uhd]));
        return new(locator,
            settings,
            runner ?? new FakeProcessRunner(),
            new FakeGameProcessMonitor(isRunning: running),
            installs);
    }

    private string CreateProgram(string name)
    {
        var folder = Path.Combine(_root, "WWMI");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, new byte[] { 0 });
        return path;
    }

    [Fact]
    public void 正常启动_带上DX和包体参数()
    {
        var runner = new FakeProcessRunner();
        var launcher = Create(runner: runner);
        launcher.SaveOptions(new LaunchOptions(GraphicsApi.DirectX12, null));

        var outcome = launcher.Launch();

        Assert.Equal(GameLaunchResult.Started, outcome.Result);
        Assert.Equal(Uhd, outcome.Bundle);
        Assert.False(outcome.HasOtherBundles);
        Assert.Equal((Path.Combine(GameDir, "Wuthering Waves.exe"), "-dx12 -krqlv=uhd", GameDir), runner.LastStart);
    }

    [Fact]
    public void 装了多个包体_默认用最高清的_并提示可以切换()
    {
        var runner = new FakeProcessRunner();

        var outcome = Create(runner: runner, bundles: [Hd, Uhd]).Launch();

        Assert.Equal(Uhd, outcome.Bundle);
        Assert.True(outcome.HasOtherBundles);
        Assert.Equal("-dx12 -krqlv=uhd", runner.LastStart?.Arguments);
    }

    [Fact]
    public void 用户在设置里选了别的包体_按用户选的启动()
    {
        var runner = new FakeProcessRunner();
        var launcher = Create(runner: runner, bundles: [Hd, Uhd]);
        launcher.SaveOptions(new LaunchOptions(GraphicsApi.DirectX12, null, PreferredBundle: "HD"));

        Assert.Equal(Hd, launcher.Launch().Bundle);
        Assert.Equal("-dx12 -krqlv=hd", runner.LastStart?.Arguments);
    }

    [Fact]
    public void 读不到包体_返回BundleNotFound_不启动()
    {
        var runner = new FakeProcessRunner();

        var outcome = Create(runner: runner, bundles: []).Launch();

        Assert.Equal(GameLaunchResult.BundleNotFound, outcome.Result);
        Assert.Null(runner.LastStart);
    }

    [Fact]
    public void 读不到包体_但用户手动写了krqlv_照常启动()
    {
        var runner = new FakeProcessRunner();
        var launcher = Create(runner: runner, bundles: []);
        launcher.SaveOptions(new LaunchOptions(GraphicsApi.DirectX12, "-krqlv=uhd"));

        Assert.Equal(GameLaunchResult.Started, launcher.Launch().Result);
        Assert.Equal("-dx12 -krqlv=uhd", runner.LastStart?.Arguments);
    }

    [Fact]
    public void 游戏已经在运行_不再启动()
    {
        var runner = new FakeProcessRunner();

        Assert.Equal(GameLaunchResult.AlreadyRunning, Create(runner: runner, running: true).Launch().Result);
        Assert.Null(runner.LastStart);
    }

    [Fact]
    public void 找不到游戏目录_返回GameNotFound()
    {
        Assert.Equal(GameLaunchResult.GameNotFound, Create(gameDir: null).Launch().Result);
    }

    [Fact]
    public void 用户取消管理员授权_返回Cancelled()
    {
        var runner = new FakeProcessRunner(new Win32Exception(1223));
        Assert.Equal(GameLaunchResult.Cancelled, Create(runner: runner).Launch().Result);
    }

    [Fact]
    public void 其他启动错误_返回Failed()
    {
        var runner = new FakeProcessRunner(new Win32Exception(2));
        Assert.Equal(GameLaunchResult.Failed, Create(runner: runner).Launch().Result);
    }

    [Fact]
    public void 从没保存过启动选项_默认使用DX12_默认启动程序()
    {
        var options = Create().GetOptions();

        Assert.Equal(GraphicsApi.DirectX12, options.GraphicsApi);
        Assert.Equal(LaunchProgram.Default, options.Program);
        Assert.Null(options.CustomProgramPath);
    }

    // ===== 自定义启动程序 =====

    [Fact]
    public void 自定义启动程序_用它启动_参数照常_工作目录是它所在的文件夹()
    {
        var loader = CreateProgram("WWMI Loader.exe");
        var runner = new FakeProcessRunner();
        var launcher = Create(runner: runner);
        launcher.SaveOptions(new LaunchOptions(GraphicsApi.DirectX11, "-foo", Program: LaunchProgram.Custom, CustomProgramPath: loader));

        var outcome = launcher.Launch();

        Assert.Equal(GameLaunchResult.Started, outcome.Result);
        Assert.Equal((loader, "-dx11 -krqlv=uhd -foo", Path.GetDirectoryName(loader)!), runner.LastStart);
    }

    [Fact]
    public void 自定义启动程序不存在_不启动_结果带上路径()
    {
        var missing = Path.Combine(_root, "WWMI", "WWMI Loader.exe");
        var runner = new FakeProcessRunner();
        var launcher = Create(runner: runner);
        launcher.SaveOptions(new LaunchOptions(GraphicsApi.DirectX12, null, Program: LaunchProgram.Custom, CustomProgramPath: missing));

        var outcome = launcher.Launch();

        Assert.Equal(GameLaunchResult.CustomProgramNotFound, outcome.Result);
        Assert.Equal(missing, outcome.ProgramPath);
        Assert.Null(runner.LastStart);
    }

    [Fact]
    public void 选了自定义但没选程序_不启动()
    {
        var runner = new FakeProcessRunner();
        var launcher = Create(runner: runner);
        launcher.SaveOptions(new LaunchOptions(GraphicsApi.DirectX12, null, Program: LaunchProgram.Custom));

        var outcome = launcher.Launch();

        Assert.Equal(GameLaunchResult.CustomProgramNotFound, outcome.Result);
        Assert.Null(outcome.ProgramPath);
        Assert.Null(runner.LastStart);
    }

    [Fact]
    public void 切回默认_保留自定义路径_按默认启动()
    {
        var loader = CreateProgram("WWMI Loader.exe");
        var runner = new FakeProcessRunner();
        var launcher = Create(runner: runner);
        launcher.SaveOptions(new LaunchOptions(GraphicsApi.DirectX12, null, Program: LaunchProgram.Default, CustomProgramPath: loader));

        var options = launcher.GetOptions();
        launcher.Launch();

        Assert.Equal(LaunchProgram.Default, options.Program);
        Assert.Equal(loader, options.CustomProgramPath);
        Assert.Equal(Path.Combine(GameDir, "Wuthering Waves.exe"), runner.LastStart?.FileName);
    }
}