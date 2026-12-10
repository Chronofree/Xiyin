using Microsoft.Extensions.DependencyInjection;
using Xiyin.Core;
using Xiyin.Core.Game;
using Xunit.Abstractions;

namespace Xiyin.Tests.Game;

public sealed class RealLaunchTests(ITestOutputHelper output)
{
    [Fact]
    public void 本机实测_真的启动游戏并检测到进程()
    {
        if (Environment.GetEnvironmentVariable("XIYIN_REAL_LAUNCH") != "1")
        {
            output.WriteLine("未开启 XIYIN_REAL_LAUNCH，跳过。");
            return;
        }

        using var provider = new ServiceCollection().AddXiyinCore().BuildServiceProvider();
        var launcher = provider.GetRequiredService<IGameLauncher>();
        var monitor = provider.GetRequiredService<IGameProcessMonitor>();

        var outcome = launcher.Launch();
        output.WriteLine($"启动结果：{outcome.Result}，包体：{outcome.Bundle?.DisplayName ?? "（无）"}");
        Assert.True(outcome.Result is GameLaunchResult.Started or GameLaunchResult.AlreadyRunning);

        for (var i = 0; i < 60 && !monitor.IsRunning(); i++)
        {
            Thread.Sleep(1000);
        }

        Assert.True(monitor.IsRunning(), "60 秒内没有检测到 Client-Win64-Shipping 进程");
        output.WriteLine($"检测到游戏在运行，目录：{monitor.GetRunningGameDirectory() ?? "（读不到进程路径）"}");
    }
}