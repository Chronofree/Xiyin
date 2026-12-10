using Xiyin.Core.Game;

namespace Xiyin.Core.Lifecycle;

public sealed class RestorePlan
{
    private readonly Lock _lock = new();
    private bool _pending;

    public bool IsPending
    {
        get
        {
            lock (_lock)
            {
                return _pending;
            }
        }
    }

    public bool Collapsed(bool gameRunning)
    {
        lock (_lock)
        {
            _pending = gameRunning;
            return !gameRunning;
        }
    }

    public bool ShouldRestore(GameEvent change)
    {
        if (change.Kind != GameEventKind.Stopped)
        {
            return false;
        }

        lock (_lock)
        {
            if (!_pending)
            {
                return false;
            }

            _pending = false;
            return true;
        }
    }
}