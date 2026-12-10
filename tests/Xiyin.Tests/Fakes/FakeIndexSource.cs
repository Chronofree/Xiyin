using Xiyin.Core.Resource;

namespace Xiyin.Tests.Fakes;

public sealed class FakeIndexSource(LauncherIndex? index) : IResourceIndexSource
{
    public LauncherIndex? Index { get; set; } = index;

    public Task<LauncherIndex?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(Index);
}
