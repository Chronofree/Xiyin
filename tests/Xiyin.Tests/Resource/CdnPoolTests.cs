using Xiyin.Core.Resource;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class CdnPoolTests
{
    private const int Mb = 1024 * 1024;

    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero));

    private CdnPool Ranked(params (string Url, double Speed)[] speeds)
    {
        var pool = new CdnPool(speeds.Select(s => s.Url).ToList(), _time);
        pool.Rank(speeds.Select(s => new CdnSpeed(s.Url, s.Speed)).ToList());
        return pool;
    }

    // 从当前节点按这个速度下载 20 秒，返回最后一次的结果
    private bool Download(CdnPool pool, int bytesPerSecond)
    {
        var url = pool.Current;
        var left = pool.ReportBytes(url, bytesPerSecond);
        for (var i = 0; i < 20 && !left; i++)
        {
            _time.Now += TimeSpan.FromSeconds(1);
            left = pool.ReportBytes(url, bytesPerSecond);
        }

        return left;
    }

    [Fact]
    public void 当前节点出错_换下一个_到头后回到第一个()
    {
        var pool = new CdnPool(["a", "b"]);

        Assert.Equal("a", pool.Current);
        pool.ReportFailure("a");
        Assert.Equal("b", pool.Current);
        pool.ReportFailure("b");
        Assert.Equal("a", pool.Current);
    }

    [Fact]
    public void 已经换掉的节点再报错_不重复切换()
    {
        var pool = new CdnPool(["a", "b", "c"]);

        pool.ReportFailure("a");
        pool.ReportFailure("a");

        Assert.Equal("b", pool.Current);
    }

    [Fact]
    public void 没有节点_报错()
    {
        Assert.Throws<ArgumentException>(() => new CdnPool([]));
    }

    [Fact]
    public void 只有一个节点_不用测速()
    {
        Assert.False(new CdnPool(["a"]).NeedsRanking);
        Assert.True(new CdnPool(["a", "b"]).NeedsRanking);
    }

    [Fact]
    public void 测速后_从快到慢排_先用最快的()
    {
        var pool = Ranked(("a", 0), ("b", 5 * Mb), ("c", 20 * Mb));

        Assert.False(pool.NeedsRanking);
        Assert.Equal(new[] { "c", "b", "a" }, pool.All);
        Assert.Equal("c", pool.Current);
    }

    [Fact]
    public void 明显变慢_换到最快的另一个()
    {
        var pool = Ranked(("a", 20 * Mb), ("b", 5 * Mb), ("c", 10 * Mb));

        Assert.True(Download(pool, 1 * Mb));

        Assert.Equal("c", pool.Current);
        Assert.True(pool.ReportBytes("a", 1));
    }

    [Fact]
    public void 慢了但不到别的节点一半的程度_不换()
    {
        var pool = Ranked(("a", 20 * Mb), ("b", 10 * Mb));

        Assert.False(Download(pool, 6 * Mb));
        Assert.Equal("a", pool.Current);
    }

    [Fact]
    public void 大家都慢_每个最多试一次_不来回换()
    {
        var pool = Ranked(("a", 20 * Mb), ("b", 15 * Mb), ("c", 10 * Mb));

        Assert.True(Download(pool, 1 * Mb));
        Assert.Equal("b", pool.Current);
        Assert.True(Download(pool, 1 * Mb));
        Assert.Equal("c", pool.Current);
        Assert.False(Download(pool, 1 * Mb));
        Assert.False(Download(pool, 1 * Mb));
        Assert.Equal("c", pool.Current);
    }

    [Fact]
    public void 中间停下来合成_不算慢()
    {
        var pool = Ranked(("a", 20 * Mb), ("b", 10 * Mb));
        pool.ReportBytes("a", Mb);

        _time.Now += TimeSpan.FromMinutes(3);

        Assert.False(pool.ReportBytes("a", Mb));
        Assert.Equal("a", pool.Current);
    }

    [Fact]
    public void 没测过速_不按速度换()
    {
        var pool = new CdnPool(["a", "b"], _time);

        Assert.False(Download(pool, 1024));
        Assert.Equal("a", pool.Current);
    }

    [Fact]
    public void 因出错换掉的节点_还在下载的不受影响()
    {
        var pool = Ranked(("a", 20 * Mb), ("b", 10 * Mb));

        pool.ReportFailure("a");

        Assert.False(pool.ReportBytes("a", 1));
    }
}
