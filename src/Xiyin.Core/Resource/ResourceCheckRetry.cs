using Xiyin.Core.Common;
using Xiyin.Core.Logging;

namespace Xiyin.Core.Resource;

// 检查更新失败后自动重试；别处检查成功时停止，有资源任务时只等待
public sealed class ResourceCheckRetry
{
    private readonly IResourceCheckService _checks;
    private readonly Func<bool> _isBusy;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly object _lock = new();
    private CancellationTokenSource? _pending;

    public ResourceCheckRetry(
        IResourceCheckService checks, Func<bool> isBusy, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _checks = checks;
        _isBusy = isBusy;
        _delay = delay ?? ((span, token) => Task.Delay(span, token));
        checks.Completed += OnCompleted;
    }

    // 检查结束或不再重试时触发，在线程池上调用
    public event Action? Changed;

    // 之后还会自动重试
    public bool IsPending
    {
        get
        {
            lock (_lock)
            {
                return _pending is not null;
            }
        }
    }

    private void OnCompleted()
    {
        CancellationTokenSource? started = null;
        CancellationTokenSource? stopped = null;
        lock (_lock)
        {
            if (!_checks.LastFailed)
            {
                stopped = _pending;
                _pending = null;
            }
            else if (_pending is null)
            {
                started = new CancellationTokenSource();
                _pending = started;
            }
        }

        stopped?.Cancel();
        if (started is not null)
        {
            _ = RunAsync(started);
        }

        Changed?.Invoke();
    }

    private async Task RunAsync(CancellationTokenSource source)
    {
        try
        {
            for (var attempt = 1; RetryDelays.After(attempt) is { } delay; attempt++)
            {
                Log.Info("资源", $"{delay.TotalMinutes:0} 分钟后重新检查更新");
                do
                {
                    await _delay(delay, source.Token);
                }
                while (_isBusy());

                await _checks.CheckAsync();
                if (!_checks.LastFailed)
                {
                    return;
                }
            }

            Log.Warning("资源", "多次检查更新失败，不再自动重试");
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            Log.Warning("资源", "自动重试检查更新出错", e);
        }
        finally
        {
            Finish(source);
        }
    }

    // 已经被别处的成功结果停掉时不用再通知
    private void Finish(CancellationTokenSource source)
    {
        lock (_lock)
        {
            if (_pending != source)
            {
                return;
            }

            _pending = null;
        }

        Changed?.Invoke();
    }
}
