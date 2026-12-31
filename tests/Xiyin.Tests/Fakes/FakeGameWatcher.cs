using Xiyin.Core.Game;

namespace Xiyin.Tests.Fakes;

// 状态和事件都由测试设置
public sealed class FakeGameWatcher : IGameWatcher
{
    public GameRunState State { get; set; } = GameRunState.NotRunning;

    public GameSession? Current => null;

    // 查进程时执行，模拟查到的结果或出错
    public Action? OnRefresh { get; set; }

    public event EventHandler<GameEvent>? Changed;

    public void Raise(GameEventKind kind) =>
        Changed?.Invoke(this, new GameEvent(kind, null, DateTimeOffset.UnixEpoch));

    public void Raise(GameEventKind kind, GameRunState state)
    {
        State = state;
        Raise(kind);
    }

    public void Start()
    {
    }

    public bool BeginLaunch() => true;

    public void CancelLaunch()
    {
    }

    public void RefreshNow() => OnRefresh?.Invoke();
}
