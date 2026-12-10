using Xiyin.Core.Game;
using Xunit.Abstractions;

namespace Xiyin.Tests.Game;

public sealed class RealRegistryTests(ITestOutputHelper output)
{
    [Fact]
    public void 本机实测_能从注册表找到游戏目录()
    {
        var entries = new WindowsUninstallRegistry().FindGameEntries();
        if (entries.Count == 0)
        {
            output.WriteLine("本机没有安装鸣潮（例如 CI），跳过。");
            return;
        }

        var directory = GameDirectory.FromUninstallEntry(entries[0]);
        output.WriteLine($"找到：{directory}");
        Assert.NotNull(directory);
    }
}