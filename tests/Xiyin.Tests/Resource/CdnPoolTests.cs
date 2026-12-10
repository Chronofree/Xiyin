using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class CdnPoolTests
{
    [Fact]
    public void 当前服务器出错_换下一个_到头后回到第一个()
    {
        var pool = new CdnPool(["a", "b"]);

        Assert.Equal("a", pool.Current);
        pool.ReportFailure("a");
        Assert.Equal("b", pool.Current);
        pool.ReportFailure("b");
        Assert.Equal("a", pool.Current);
    }

    [Fact]
    public void 已经换掉的服务器再报错_不重复切换()
    {
        var pool = new CdnPool(["a", "b", "c"]);

        pool.ReportFailure("a");
        pool.ReportFailure("a");

        Assert.Equal("b", pool.Current);
    }

    [Fact]
    public void 没有服务器_报错()
    {
        Assert.Throws<ArgumentException>(() => new CdnPool([]));
    }
}
