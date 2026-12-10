using Xiyin.Core.Resource;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class TransferProgressTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 21, 16, 0, 0, TimeSpan.FromHours(8));
    private const long Mb = 1024 * 1024;

    private readonly ManualTimeProvider _time = new(Start);

    [Fact]
    public void 刚开始_没有速度和剩余时间()
    {
        var progress = new TransferProgress(100 * Mb, _time);

        var snapshot = progress.Sample();

        Assert.Null(snapshot.BytesPerSecond);
        Assert.Null(snapshot.Remaining);
        Assert.Equal(0d, snapshot.Fraction);
    }

    [Fact]
    public void 按最近下载的字节计算速度和剩余时间()
    {
        var progress = new TransferProgress(100 * Mb, _time);
        progress.Sample();

        progress.AddDownloaded(10 * Mb);
        _time.Now = Start.AddSeconds(2);
        var snapshot = progress.Sample();

        Assert.Equal((double)(5 * Mb), snapshot.BytesPerSecond);
        Assert.Equal(TimeSpan.FromSeconds(18), snapshot.Remaining);
        Assert.Equal(0.1, snapshot.Fraction, 3);
    }

    [Fact]
    public void 本来就有的字节_算完成不算速度()
    {
        var progress = new TransferProgress(100 * Mb, _time);
        progress.Sample();

        progress.AddExisting(50 * Mb);
        _time.Now = Start.AddSeconds(2);
        var snapshot = progress.Sample();

        Assert.Equal(50 * Mb, snapshot.DoneBytes);
        Assert.Equal(0d, snapshot.BytesPerSecond);
        Assert.Null(snapshot.Remaining);
    }

    [Fact]
    public void 只看最近5秒()
    {
        var progress = new TransferProgress(100 * Mb, _time);
        progress.Sample();
        progress.AddDownloaded(10 * Mb);
        _time.Now = Start.AddSeconds(10);
        progress.Sample();

        _time.Now = Start.AddSeconds(11);
        var snapshot = progress.Sample();

        Assert.Equal(0d, snapshot.BytesPerSecond);
    }

    [Fact]
    public void 失败时撤回的字节_从已完成里减掉()
    {
        var progress = new TransferProgress(100, _time);

        progress.AddDownloaded(60);
        progress.AddDownloaded(-60);

        Assert.Equal(0, progress.DoneBytes);
    }
}
