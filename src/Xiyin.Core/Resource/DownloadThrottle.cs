namespace Xiyin.Core.Resource;

// 下载限速：所有下载共用；Limit 为每秒字节数，0 表示不限，改了立即生效
public sealed class DownloadThrottle
{
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly object _lock = new();
    private long _limit;
    private double _tokens;
    private DateTimeOffset _last;

    public DownloadThrottle(TimeProvider time, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _time = time;
        _delay = delay ?? ((span, token) => Task.Delay(span, time, token));
        _last = time.GetUtcNow();
    }

    public long Limit
    {
        get
        {
            lock (_lock)
            {
                return _limit;
            }
        }
        set
        {
            lock (_lock)
            {
                _limit = Math.Max(0, value);
                _tokens = 0;
                _last = _time.GetUtcNow();
            }
        }
    }

    // 读到 bytes 个字节后调用，超出限额时等待
    public async ValueTask WaitAsync(int bytes, CancellationToken cancellationToken)
    {
        while (true)
        {
            TimeSpan wait;
            lock (_lock)
            {
                if (_limit <= 0)
                {
                    return;
                }

                var now = _time.GetUtcNow();
                _tokens = Math.Min(_limit, _tokens + (now - _last).TotalSeconds * _limit);
                _last = now;

                // 一次读的量超过每秒限额时，攒满一秒的额度就放行，欠的下次补
                var needed = Math.Min(bytes, _limit);
                if (_tokens >= needed)
                {
                    _tokens -= bytes;
                    return;
                }

                wait = TimeSpan.FromSeconds((needed - _tokens) / _limit);
            }

            await _delay(wait, cancellationToken);
        }
    }
}
