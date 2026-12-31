using Xiyin.Core.Resource;

namespace Xiyin.Tests.Resource;

public sealed class ResourceTaskRunnerTests
{
    private readonly ResourceTaskRunner _runner = new(TimeProvider.System);

    private static ResourceJob Job(Func<ResourceTaskContext, CancellationToken, Task> run) =>
        new(ResourceOperation.Repair, "3.8.0", run);

    // 第一次执行一直等到被取消，之后的执行马上完成
    private static ResourceJob BlockFirstRun(Action? onRun = null)
    {
        var runs = 0;
        return Job(async (_, token) =>
        {
            onRun?.Invoke();
            if (Interlocked.Increment(ref runs) == 1)
            {
                await Task.Delay(Timeout.Infinite, token);
            }
        });
    }

    [Fact]
    public async Task 执行完成_记录阶段和进度()
    {
        _runner.Start(Job((context, _) =>
        {
            context.SetStage(ResourceStage.Downloading, 100);
            context.Transfer.AddDownloaded(100);
            return Task.CompletedTask;
        }));

        await _runner.WaitAsync();

        var current = _runner.Current!;
        Assert.Equal(ResourceTaskStatus.Completed, current.Status);
        Assert.Equal(ResourceStage.Downloading, current.Stage);
        Assert.Equal(100, current.Transfer.DoneBytes);
        Assert.Equal("3.8.0", current.TargetVersion);
    }

    [Fact]
    public async Task 已有任务在执行_不能再开始()
    {
        Assert.True(_runner.Start(BlockFirstRun()));

        Assert.False(_runner.Start(Job((_, _) => Task.CompletedTask)));

        _runner.Cancel();
        await _runner.WaitAsync();
    }

    [Fact]
    public async Task 暂停后继续_整个重新执行()
    {
        var runs = 0;
        _runner.Start(BlockFirstRun(() => Interlocked.Increment(ref runs)));

        _runner.Pause();
        await _runner.WaitAsync();
        Assert.Equal(ResourceTaskStatus.Paused, _runner.Current!.Status);

        Assert.True(_runner.Resume());
        await _runner.WaitAsync();
        Assert.Equal(ResourceTaskStatus.Completed, _runner.Current!.Status);
        Assert.Equal(2, runs);
    }

    [Fact]
    public async Task 因游戏暂停_继续后清除原因()
    {
        _runner.Start(BlockFirstRun());

        _runner.Pause(byGame: true);
        await _runner.WaitAsync();
        Assert.True(_runner.Current!.PausedByGame);

        _runner.Resume();
        await _runner.WaitAsync();
        Assert.False(_runner.Current!.PausedByGame);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task 停止过程中用户和游戏都要暂停_算用户暂停(bool gameFirst)
    {
        var stop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _runner.Start(Job(async (_, token) =>
        {
            await stop.Task;
            token.ThrowIfCancellationRequested();
        }));

        _runner.Pause(byGame: gameFirst);
        _runner.Pause(byGame: !gameFirst);
        stop.SetResult();
        await _runner.WaitAsync();

        Assert.Equal(ResourceTaskStatus.Paused, _runner.Current!.Status);
        Assert.False(_runner.Current!.PausedByGame);
    }

    [Fact]
    public void 因游戏暂停后用户再暂停_改为用户暂停并通知()
    {
        var changes = 0;
        _runner.Restore(Job((_, _) => Task.CompletedTask), ResourceStage.Downloading, 1, 2, pausedByGame: true);
        _runner.Changed += () => changes++;
        Assert.True(_runner.Current!.PausedByGame);

        _runner.Pause();
        _runner.Pause();

        Assert.False(_runner.Current!.PausedByGame);
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task 执行中取消_清除任务()
    {
        _runner.Start(BlockFirstRun());

        _runner.Cancel();
        await _runner.WaitAsync();

        Assert.Null(_runner.Current);
        Assert.False(_runner.Resume());
    }

    [Fact]
    public async Task 暂停中取消_清除任务()
    {
        _runner.Start(BlockFirstRun());
        _runner.Pause();
        await _runner.WaitAsync();

        _runner.Cancel();

        Assert.Null(_runner.Current);
    }

    [Fact]
    public async Task 出错_记录错误种类和文件_可以重试()
    {
        var runs = 0;
        _runner.Start(Job((_, _) => Interlocked.Increment(ref runs) == 1
            ? throw new ResourceTaskException(ResourceError.DiskFull, "Client/a.pak")
            : Task.CompletedTask));

        await _runner.WaitAsync();
        var failed = _runner.Current!;
        Assert.Equal(ResourceTaskStatus.Failed, failed.Status);
        Assert.Equal(ResourceError.DiskFull, failed.Error);
        Assert.Equal("Client/a.pak", failed.ErrorDetail);

        Assert.True(_runner.Resume());
        await _runner.WaitAsync();
        Assert.Equal(ResourceTaskStatus.Completed, _runner.Current!.Status);
        Assert.Equal(ResourceError.None, _runner.Current!.Error);
    }

    [Fact]
    public async Task 开始_换阶段_结束时都通知()
    {
        var changes = 0;
        _runner.Changed += () => Interlocked.Increment(ref changes);

        _runner.Start(Job((context, _) =>
        {
            context.SetStage(ResourceStage.Downloading, 10);
            context.SetStage(ResourceStage.Verifying, 10);
            return Task.CompletedTask;
        }));
        await _runner.WaitAsync();

        Assert.Equal(4, changes);
    }

    [Fact]
    public async Task 恢复暂停的任务_显示上次进度_继续时重新执行()
    {
        var runs = 0;
        var changes = 0;
        _runner.Changed += () => Interlocked.Increment(ref changes);

        Assert.True(_runner.Restore(Job((_, _) =>
        {
            Interlocked.Increment(ref runs);
            return Task.CompletedTask;
        }), ResourceStage.Downloading, 960, 1000));

        var restored = _runner.Current!;
        Assert.Equal(ResourceTaskStatus.Paused, restored.Status);
        Assert.Equal(ResourceStage.Downloading, restored.Stage);
        Assert.Equal(960, restored.Transfer.DoneBytes);
        Assert.Equal(1000, restored.Transfer.TotalBytes);
        Assert.Null(restored.Transfer.BytesPerSecond);
        Assert.Equal(1, changes);
        Assert.Equal(0, runs);

        Assert.True(_runner.Resume());
        await _runner.WaitAsync();
        Assert.Equal(ResourceTaskStatus.Completed, _runner.Current!.Status);
        Assert.Equal(1, runs);
    }

    [Fact]
    public async Task 已有任务时_不能恢复()
    {
        _runner.Start(BlockFirstRun());

        Assert.False(_runner.Restore(Job((_, _) => Task.CompletedTask), ResourceStage.Downloading, 1, 2));

        _runner.Cancel();
        await _runner.WaitAsync();
    }

    [Fact]
    public async Task 完成后可以开始新任务()
    {
        _runner.Start(Job((_, _) => Task.CompletedTask));
        await _runner.WaitAsync();

        Assert.True(_runner.Start(new ResourceJob(ResourceOperation.Update, "3.9.0", (_, _) => Task.CompletedTask)));
        await _runner.WaitAsync();

        Assert.Equal(ResourceOperation.Update, _runner.Current!.Operation);
    }
}
