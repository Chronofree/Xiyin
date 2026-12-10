using Xiyin.Core.Game;

namespace Xiyin.Tests.Game;

public sealed class GameDirectoryTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    public GameDirectoryTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string CreateLauncherRoot()
    {
        var root = Path.Combine(_root, "Wuthering Waves");
        var game = Path.Combine(root, GameDirectory.GameFolderName);
        Directory.CreateDirectory(Path.Combine(game, "Client"));
        File.WriteAllText(Path.Combine(game, GameDirectory.StartExeName), "");
        File.WriteAllText(Path.Combine(root, "launcher.exe"), "");
        return root;
    }

    private string GameDir(string launcherRoot) => Path.Combine(launcherRoot, GameDirectory.GameFolderName);

    [Fact]
    public void IsValid_有启动程序和Client_返回true()
    {
        var root = CreateLauncherRoot();
        Assert.True(GameDirectory.IsValid(GameDir(root)));
    }

    [Fact]
    public void IsValid_缺少Client文件夹_返回false()
    {
        var root = CreateLauncherRoot();
        Directory.Delete(Path.Combine(GameDir(root), "Client"));
        Assert.False(GameDirectory.IsValid(GameDir(root)));
    }

    [Fact]
    public void Normalize_选的是游戏目录_原样返回()
    {
        var root = CreateLauncherRoot();
        Assert.Equal(GameDir(root), GameDirectory.Normalize(GameDir(root)));
    }

    [Fact]
    public void Normalize_选的是启动器根目录_返回里面的游戏目录()
    {
        var root = CreateLauncherRoot();
        Assert.Equal(GameDir(root), GameDirectory.Normalize(root));
    }

    [Fact]
    public void Normalize_无关目录_返回null()
    {
        Assert.Null(GameDirectory.Normalize(_root));
    }

    [Theory]
    [InlineData(@"""E:\Wuthering Waves\uninst.exe""", @"E:\Wuthering Waves")]
    [InlineData(@"E:\Wuthering Waves\launcher.exe", @"E:\Wuthering Waves")]
    [InlineData(@"E:\Wuthering Waves\launcher.exe,0", @"E:\Wuthering Waves")]
    [InlineData(@"""E:\Wuthering Waves\uninst.exe"" /S", @"E:\Wuthering Waves")]
    public void DirectoryOf_各种写法_都能取出文件夹(string input, string expected)
    {
        Assert.Equal(expected, GameDirectory.DirectoryOf(input));
    }

    [Fact]
    public void FromUninstallEntry_InstallLocation为空_用DisplayIcon推出游戏目录()
    {
        var root = CreateLauncherRoot();
        var entry = new UninstallEntry("鸣潮", "", Path.Combine(root, "launcher.exe"), null);

        Assert.Equal(GameDir(root), GameDirectory.FromUninstallEntry(entry));
    }

    [Fact]
    public void FromUninstallEntry_只有带引号的UninstallString_也能推出()
    {
        var root = CreateLauncherRoot();
        var entry = new UninstallEntry("鸣潮", null, null, $"\"{Path.Combine(root, "uninst.exe")}\"");

        Assert.Equal(GameDir(root), GameDirectory.FromUninstallEntry(entry));
    }

    [Fact]
    public void FromGameExecutable_标准路径_返回游戏目录()
    {
        var exe = @"E:\Wuthering Waves\Wuthering Waves Game\Client\Binaries\Win64\Client-Win64-Shipping.exe";
        Assert.Equal(@"E:\Wuthering Waves\Wuthering Waves Game", GameDirectory.FromGameExecutable(exe));
    }

    [Fact]
    public void FromGameExecutable_路径结构不对_返回null()
    {
        Assert.Null(GameDirectory.FromGameExecutable(@"C:\Windows\System32\notepad.exe"));
    }
}