using Xiyin.Core.Activity;

namespace Xiyin.Tests.Fakes;

public sealed class FakeActivityService : IActivityService
{
    public ActivityData? Data { get; set; }

    public ActivityData? Get() => Data;

    public Task<bool> RefreshIfStaleAsync() => Task.FromResult(false);
}
