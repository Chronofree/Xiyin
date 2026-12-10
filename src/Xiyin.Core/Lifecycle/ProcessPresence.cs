namespace Xiyin.Core.Lifecycle;

public sealed class ProcessPresence : IDisposable
{
    private readonly Mutex _mutex;

    private ProcessPresence(Mutex mutex) => _mutex = mutex;

    public static ProcessPresence? TryClaim(string name)
    {
        var mutex = new Mutex(false, name, out var createdNew);
        if (createdNew)
        {
            return new ProcessPresence(mutex);
        }

        mutex.Dispose();
        return null;
    }

    public static bool Exists(string name)
    {
        if (!Mutex.TryOpenExisting(name, out var mutex))
        {
            return false;
        }

        mutex.Dispose();
        return true;
    }

    public void Dispose() => _mutex.Dispose();
}