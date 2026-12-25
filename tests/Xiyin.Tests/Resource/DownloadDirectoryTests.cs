using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class DownloadDirectoryTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_game))
        {
            Directory.Delete(_game, recursive: true);
        }
    }

    [Fact]
    public void 临时目录在游戏目录下_按版本分文件夹()
    {
        Assert.Equal(Path.Combine(_game, "XiyinDownload", "3.9.0"), DownloadDirectory.ForVersion(_game, "3.9.0"));
    }

    [Fact]
    public void 只保留指定版本的文件夹()
    {
        Directory.CreateDirectory(DownloadDirectory.ForVersion(_game, "3.8.0"));
        File.WriteAllText(Path.Combine(DownloadDirectory.ForVersion(_game, "3.8.0"), "a.bin"), "x");
        Directory.CreateDirectory(DownloadDirectory.ForVersion(_game, "3.9.0"));

        DownloadDirectory.RemoveOthers(_game, "3.9.0");

        Assert.False(Directory.Exists(DownloadDirectory.ForVersion(_game, "3.8.0")));
        Assert.True(Directory.Exists(DownloadDirectory.ForVersion(_game, "3.9.0")));
    }

    [Fact]
    public void 只删临时目录里的文件夹()
    {
        var saved = Path.Combine(_game, "Client", "Saved");
        Directory.CreateDirectory(saved);
        Directory.CreateDirectory(DownloadDirectory.ForVersion(_game, "3.9.0"));

        Assert.False(DownloadDirectory.Remove(saved));
        Assert.False(DownloadDirectory.Remove(_game));
        Assert.True(Directory.Exists(saved));

        Assert.True(DownloadDirectory.Remove(DownloadDirectory.ForVersion(_game, "3.9.0")));
        Assert.False(Directory.Exists(DownloadDirectory.Root(_game)));
    }

    [Theory]
    [InlineData("3.9.0", "3.9.0", true)]
    [InlineData("3.9.0", "", true)]
    [InlineData("", "3.9.0", true)]
    [InlineData("3.9.0", "3.9", false)]
    public void 文件夹是否重叠(string a, string b, bool expected)
    {
        Assert.Equal(expected, DownloadDirectory.Overlaps(DownloadDirectory.ForVersion(_game, a), DownloadDirectory.ForVersion(_game, b)));
    }

    [Fact]
    public void 全部删除_没有临时目录时不报错()
    {
        DownloadDirectory.RemoveAll(_game);
        DownloadDirectory.RemoveOthers(_game, "3.9.0");

        Directory.CreateDirectory(DownloadDirectory.ForVersion(_game, "3.9.0"));
        DownloadDirectory.RemoveAll(_game);

        Assert.False(Directory.Exists(DownloadDirectory.Root(_game)));
    }
}
