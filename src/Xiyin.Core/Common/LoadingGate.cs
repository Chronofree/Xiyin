namespace Xiyin.Core.Common;

public sealed class LoadingGate
{
    public static readonly TimeSpan DefaultDelay = TimeSpan.FromMilliseconds(300);

    private readonly Func<CancellationToken, Task> _delay;
    private int _version;

    public LoadingGate(TimeProvider time) : this(time, DefaultDelay)
    {
    }

    public LoadingGate(TimeProvider time, TimeSpan delay)
        : this(token => Task.Delay(delay, time, token))
    {
    }

    public LoadingGate(Func<CancellationToken, Task> delay) => _delay = delay;

    public int Begin() => Interlocked.Increment(ref _version);

    public void Invalidate() => Interlocked.Increment(ref _version);

    public bool IsCurrent(int version) => Volatile.Read(ref _version) == version;

    public async Task ShowLoadingIfSlowAsync(int version, Task work, Action showLoading)
    {
        if (work.IsCompleted)
        {
            return;
        }

        using var cancel = new CancellationTokenSource();
        var delay = _delay(cancel.Token);
        var first = await Task.WhenAny(work, delay);
        cancel.Cancel();

        if (first == delay && delay.IsCompletedSuccessfully && !work.IsCompleted && IsCurrent(version))
        {
            showLoading();
        }
    }
}