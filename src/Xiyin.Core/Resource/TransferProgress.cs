namespace Xiyin.Core.Resource;

public sealed record TransferSnapshot(long DoneBytes, long TotalBytes, double? BytesPerSecond, TimeSpan? Remaining)
{
    public double Fraction => TotalBytes <= 0 ? 0 : Math.Clamp((double)DoneBytes / TotalBytes, 0, 1);
}

// 进度：已完成 = 本次下载的 + 本来就有的；速度只算本次下载的，取最近 5 秒
public sealed class TransferProgress(long totalBytes, TimeProvider time)
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MinimumSpan = TimeSpan.FromSeconds(1);

    private readonly Queue<(DateTimeOffset Time, long Downloaded)> _samples = new();
    private readonly object _lock = new();
    private long _done;
    private long _downloaded;

    public long TotalBytes { get; } = totalBytes;

    public long DoneBytes => Interlocked.Read(ref _done);

    // 失败时可以传负数，撤回没核对通过的字节
    public void AddDownloaded(long bytes)
    {
        Interlocked.Add(ref _done, bytes);
        Interlocked.Add(ref _downloaded, bytes);
    }

    public void AddExisting(long bytes) => Interlocked.Add(ref _done, bytes);

    public TransferSnapshot Sample()
    {
        var now = time.GetUtcNow();
        var downloaded = Interlocked.Read(ref _downloaded);
        double? speed = null;

        lock (_lock)
        {
            _samples.Enqueue((now, downloaded));
            while (_samples.Count > 2 && now - _samples.Peek().Time > Window)
            {
                _samples.Dequeue();
            }

            var (oldTime, oldDownloaded) = _samples.Peek();
            var span = now - oldTime;
            if (span >= MinimumSpan)
            {
                speed = Math.Max(0, downloaded - oldDownloaded) / span.TotalSeconds;
            }
        }

        var done = DoneBytes;
        TimeSpan? remaining = speed is > 0
            ? TimeSpan.FromSeconds(Math.Max(0, TotalBytes - done) / speed.Value)
            : null;
        return new TransferSnapshot(done, TotalBytes, speed, remaining);
    }
}
