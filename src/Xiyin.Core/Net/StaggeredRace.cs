using System.Diagnostics;

namespace Xiyin.Core.Net;

// 错开并行：先开始第一个，到了间隔还没结果就再开始下一个；有一个失败时马上开始下一个。
// 返回最先成功的结果，其余取消；之后才成功的结果会被释放
[DebuggerNonUserCode]
public static class StaggeredRace
{
    public static async Task<T> FirstAsync<T>(
        IReadOnlyList<Func<CancellationToken, Task<T>>> attempts,
        TimeSpan stagger,
        CancellationToken cancellationToken)
        where T : class, IDisposable
    {
        if (attempts.Count == 0)
        {
            throw new ArgumentException("没有可以尝试的连接", nameof(attempts));
        }

        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var pending = new List<Task<T>>();
        var errors = new List<Exception>();
        var next = 0;
        T? winner = null;
        try
        {
            pending.Add(attempts[next++](cancel.Token));
            while (pending.Count > 0)
            {
                var wait = next < attempts.Count
                    ? Task.Delay(stagger, cancel.Token)
                    : Task.Delay(Timeout.Infinite, cancel.Token);
                var done = await Task.WhenAny(pending.Append<Task>(wait));
                cancellationToken.ThrowIfCancellationRequested();

                if (done == wait)
                {
                    pending.Add(attempts[next++](cancel.Token));
                    continue;
                }

                var attempt = (Task<T>)done;
                pending.Remove(attempt);
                if (attempt.IsCompletedSuccessfully)
                {
                    winner = attempt.Result;
                    return winner;
                }

                errors.Add(attempt.Exception?.InnerException ?? new OperationCanceledException());
                if (next < attempts.Count)
                {
                    pending.Add(attempts[next++](cancel.Token));
                }
            }

            throw errors.Count == 1 ? errors[0] : new AggregateException("所有连接都失败了", errors);
        }
        finally
        {
            cancel.Cancel();
            foreach (var loser in pending)
            {
                _ = loser.ContinueWith(
                    t =>
                    {
                        if (t.IsCompletedSuccessfully && !ReferenceEquals(t.Result, winner))
                        {
                            t.Result.Dispose();
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
        }
    }
}
