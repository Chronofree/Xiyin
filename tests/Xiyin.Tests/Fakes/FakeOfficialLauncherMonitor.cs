using Xiyin.Core.Resource;

namespace Xiyin.Tests.Fakes;

public sealed class FakeOfficialLauncherMonitor(bool running = false) : IOfficialLauncherMonitor
{
    public bool Running { get; set; } = running;

    public bool IsRunning(string gameDirectory) => Running;
}
