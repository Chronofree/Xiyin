using Xiyin.Core.Game;

namespace Xiyin.Tests.Fakes;

public sealed class FakeGameProcessMonitor(bool isRunning = false, string? runningDirectory = null)
    : IGameProcessMonitor
{
    public List<int> ProcessIds { get; } = [];

    public Dictionary<int, DateTimeOffset> StartTimes { get; } = [];

    public bool IsRunning() => isRunning || ProcessIds.Count > 0;

    public string? GetRunningGameDirectory() => runningDirectory;

    public IReadOnlyList<int> GetProcessIds() => [.. ProcessIds];

    public DateTimeOffset? GetStartTime(int processId) =>
        StartTimes.TryGetValue(processId, out var time) ? time : null;
}