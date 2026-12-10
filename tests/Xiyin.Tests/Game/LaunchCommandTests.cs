using Xiyin.Core.Game;

namespace Xiyin.Tests.Game;

public sealed class LaunchCommandTests
{
    [Theory]
    [InlineData(GraphicsApi.DirectX12, null, "-dx12")]
    [InlineData(GraphicsApi.DirectX11, null, "-dx11")]
    [InlineData(GraphicsApi.DirectX12, "  -foo -bar  ", "-dx12 -foo -bar")]
    public void BuildArguments_各种组合(GraphicsApi api, string? extra, string expected)
    {
        Assert.Equal(expected, LaunchCommand.BuildArguments(new LaunchOptions(api, extra)));
    }

    [Fact]
    public void BuildArguments_带包体_加上krqlv参数()
    {
        var options = new LaunchOptions(GraphicsApi.DirectX12, null);
        Assert.Equal("-dx12 -krqlv=uhd", LaunchCommand.BuildArguments(options, new ResourceBundle("UHD", "uhd")));
    }

    [Fact]
    public void BuildArguments_用户已手动写了krqlv_不重复添加()
    {
        var options = new LaunchOptions(GraphicsApi.DirectX12, "-krqlv=uhd");
        Assert.Equal("-dx12 -krqlv=uhd", LaunchCommand.BuildArguments(options, new ResourceBundle("UHD", "uhd")));
    }

    private const string GameDir = @"E:\Wuthering Waves\Wuthering Waves Game";
    private const string Loader = @"E:\Mods\WWMI\WWMI Loader.exe";

    private static LaunchOptions Custom(string? path) =>
        new(GraphicsApi.DirectX12, null, Program: LaunchProgram.Custom, CustomProgramPath: path);

    [Fact]
    public void ResolveProgram_默认_游戏目录下的启动器_工作目录是游戏目录()
    {
        var target = LaunchCommand.ResolveProgram(new LaunchOptions(GraphicsApi.DirectX12, null), GameDir, _ => false);

        Assert.Equal(new LaunchTarget(Path.Combine(GameDir, "Wuthering Waves.exe"), GameDir), target);
    }

    [Fact]
    public void ResolveProgram_自定义_用所选程序_工作目录是它所在的文件夹()
    {
        var target = LaunchCommand.ResolveProgram(Custom(Loader), GameDir, _ => true);

        Assert.Equal(new LaunchTarget(Loader, @"E:\Mods\WWMI"), target);
    }

    [Fact]
    public void ResolveProgram_默认方式_不看自定义路径()
    {
        var options = new LaunchOptions(GraphicsApi.DirectX12, null, CustomProgramPath: Loader);

        Assert.Equal(Path.Combine(GameDir, "Wuthering Waves.exe"), LaunchCommand.ResolveProgram(options, GameDir, _ => true)?.FileName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData(@"WWMI Loader.exe")]
    [InlineData(@"E:\Mods\WWMI\readme.txt")]
    public void ResolveProgram_自定义_没选_相对路径_不是exe_返回空(string? path)
    {
        Assert.Null(LaunchCommand.ResolveProgram(Custom(path), GameDir, _ => true));
    }

    [Fact]
    public void ResolveProgram_自定义_文件不存在_返回空()
    {
        Assert.Null(LaunchCommand.ResolveProgram(Custom(Loader), GameDir, _ => false));
    }
}