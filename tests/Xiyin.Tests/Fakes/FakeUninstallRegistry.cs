using Xiyin.Core.Game;

namespace Xiyin.Tests.Fakes;

// params：调用时可以直接写 new FakeUninstallRegistry(entry1, entry2)
public sealed class FakeUninstallRegistry(params UninstallEntry[] entries) : IUninstallRegistry
{
    public bool WasCalled { get; private set; }

    public IReadOnlyList<UninstallEntry> FindGameEntries()
    {
        WasCalled = true;
        return entries;
    }
}