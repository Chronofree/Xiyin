using Xiyin.Core.Redeem;

namespace Xiyin.Tests.Fakes;

public sealed class FakeRedeemService : IRedeemService
{
    public RedeemList? List { get; set; }

    public bool Fails { get; set; }

    public RedeemList? Get() => Fails ? throw new InvalidOperationException("坏了") : List;

    public void SetUsed(string code, bool used) => throw new NotSupportedException();

    public Task<bool> RefreshIfDueAsync() => Task.FromResult(false);
}
