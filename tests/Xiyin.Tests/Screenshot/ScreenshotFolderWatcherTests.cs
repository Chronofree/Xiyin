using Xiyin.Core.Screenshot;

namespace Xiyin.Tests.Screenshot;

public sealed class ScreenshotFolderWatcherTests : IDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(1);

    private readonly string _folder =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    public ScreenshotFolderWatcherTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task 连续新建几张截图_停一会儿只通知一次()
    {
        var count = 0;
        var raised = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = new ScreenshotFolderWatcher(_folder, Quiet);
        watcher.Changed += (_, _) =>
        {
            Interlocked.Increment(ref count);
            raised.TrySetResult();
        };
        Assert.True(watcher.IsWatching);

        for (var i = 0; i < 5; i++)
        {
            File.WriteAllBytes(Path.Combine(_folder, $"2026111920000{i}.png"), new byte[] { 1, 2, 3 });
        }

        await raised.Task.WaitAsync(Wait);
        await Task.Delay(Quiet * 1.5);

        Assert.Equal(1, Volatile.Read(ref count));
    }

    [Fact]
    public async Task 不是图片的文件_不通知()
    {
        var raised = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = new ScreenshotFolderWatcher(_folder, Quiet);
        watcher.Changed += (_, _) => raised.TrySetResult();

        File.WriteAllText(Path.Combine(_folder, "note.txt"), "x");

        var finished = await Task.WhenAny(raised.Task, Task.Delay(Quiet * 2));
        Assert.NotSame(raised.Task, finished);
    }

    [Fact]
    public void 文件夹不存在_不监视_不报错()
    {
        using var watcher = new ScreenshotFolderWatcher(Path.Combine(_folder, "没有"), Quiet);

        Assert.False(watcher.IsWatching);
    }

    [Fact]
    public async Task 释放后_不再通知()
    {
        var raised = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher = new ScreenshotFolderWatcher(_folder, Quiet);
        watcher.Changed += (_, _) => raised.TrySetResult();
        watcher.Dispose();

        File.WriteAllBytes(Path.Combine(_folder, "20261119200000.png"), new byte[] { 1 });

        var finished = await Task.WhenAny(raised.Task, Task.Delay(Quiet * 2));
        Assert.NotSame(raised.Task, finished);
    }
}