using Xiyin.Core.Lifecycle;

namespace Xiyin.Tests.Lifecycle;

public sealed class ProcessPresenceTests
{
    private static string NewName() => $@"Local\Xiyin.Test.{Guid.NewGuid():N}";

    [Fact]
    public void 第一次占用成功_第二次失败()
    {
        var name = NewName();
        using var first = ProcessPresence.TryClaim(name);

        Assert.NotNull(first);
        Assert.Null(ProcessPresence.TryClaim(name));
    }

    [Fact]
    public void 占用期间存在_释放后不存在()
    {
        var name = NewName();
        Assert.False(ProcessPresence.Exists(name));

        var presence = ProcessPresence.TryClaim(name);
        Assert.True(ProcessPresence.Exists(name));

        presence!.Dispose();
        Assert.False(ProcessPresence.Exists(name));
    }

    [Fact]
    public void 释放后可以重新占用()
    {
        var name = NewName();
        ProcessPresence.TryClaim(name)!.Dispose();

        using var again = ProcessPresence.TryClaim(name);

        Assert.NotNull(again);
    }
}