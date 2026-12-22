using Xiyin.Core.Resource;

namespace Xiyin.Tests.Fakes;

public sealed class FakeIndexSource(LauncherIndex? index) : IResourceIndexSource
{
    public LauncherIndex? Index { get; set; } = index;

    public LauncherIndex? Last { get; private set; }

    public Task<LauncherIndex?> GetAsync(CancellationToken cancellationToken = default)
    {
        Last = Index ?? Last;
        return Task.FromResult(Index);
    }
}
