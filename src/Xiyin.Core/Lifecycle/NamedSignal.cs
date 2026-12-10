namespace Xiyin.Core.Lifecycle;

public sealed class NamedSignal : IDisposable
{
    private static readonly TimeSpan CallbackWait = TimeSpan.FromSeconds(5);

    private readonly EventWaitHandle _handle;
    private readonly bool _manualReset;
    private RegisteredWaitHandle? _registration;

    private NamedSignal(string name, bool manualReset)
    {
        _manualReset = manualReset;
        _handle = new EventWaitHandle(
            false, manualReset ? EventResetMode.ManualReset : EventResetMode.AutoReset, name);
    }

    public static NamedSignal Broadcast(string name) => new(name, manualReset: true);

    public static NamedSignal Pulse(string name) => new(name, manualReset: false);

    public void Set() => _handle.Set();

    public void Reset() => _handle.Reset();

    public void Listen(Action callback)
    {
        if (_registration is not null)
        {
            throw new InvalidOperationException("已经在监听");
        }

        _registration = ThreadPool.RegisterWaitForSingleObject(
            _handle, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: _manualReset);
    }

    public void Dispose()
    {
        if (_registration is { } registration)
        {
            _registration = null;

            using var done = new ManualResetEvent(false);
            if (registration.Unregister(done))
            {
                done.WaitOne(CallbackWait);
            }
        }

        _handle.Dispose();
    }
}