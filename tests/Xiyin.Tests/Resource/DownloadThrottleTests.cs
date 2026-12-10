using Xiyin.Core.Resource;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Resource;

public sealed class DownloadThrottleTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 21, 16, 0, 0, TimeSpan.FromHours(8));

    private readonly ManualTimeProvider _time = new(Start);
    private readonly List<TimeSpan> _waits = [];
    private readonly DownloadThrottle _throttle;

    public DownloadThrottleTests()
    {
        // 等待时把时钟往前拨
        _throttle = new DownloadThrottle(_time, (span, _) =>
        {
            _waits.Add(span);
            _time.Now += span;
            return Task.CompletedTask;
        });
    }

    private TimeSpan Elapsed => _time.Now - Start;

    [Fact]
    public async Task 不限速_不等待()
    {
        await _throttle.WaitAsync(10_000_000, default);

        Assert.Empty(_waits);
    }

    [Fact]
    public async Task 限速后_平均速度不超过限额()
    {
        _throttle.Limit = 1000;

        for (var i = 0; i < 10; i++)
        {
            await _throttle.WaitAsync(500, default);
        }

        Assert.Equal(TimeSpan.FromSeconds(5), Elapsed);
    }

    [Fact]
    public async Task 一次读的量超过每秒限额_欠的下次补上()
    {
        _throttle.Limit = 100;

        await _throttle.WaitAsync(250, default);
        Assert.Equal(TimeSpan.FromSeconds(1), Elapsed);

        await _throttle.WaitAsync(100, default);
        Assert.Equal(TimeSpan.FromSeconds(3.5), Elapsed);
    }

    [Fact]
    public async Task 空闲时攒的额度最多一秒()
    {
        _throttle.Limit = 1000;
        _time.Now = Start.AddSeconds(60);

        await _throttle.WaitAsync(1000, default);
        await _throttle.WaitAsync(1000, default);

        Assert.Single(_waits);
        Assert.Equal(TimeSpan.FromSeconds(1), _waits[0]);
    }

    [Fact]
    public async Task 取消限速_马上不再等待()
    {
        _throttle.Limit = 100;
        await _throttle.WaitAsync(100, default);
        _waits.Clear();

        _throttle.Limit = 0;
        await _throttle.WaitAsync(1_000_000, default);

        Assert.Empty(_waits);
    }
}
