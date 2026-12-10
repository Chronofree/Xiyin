using System.Diagnostics;
using Xiyin.Core.Game;

namespace Xiyin.Core.Community;

// 游戏退出后刷新一次主账号的数据（只在界面进程启动）
public sealed class GameExitRefresher(IGameWatcher watcher, ICommunityAccountStore accounts, IGameDataRefresher refresher)
{
    private bool _started;

    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        watcher.Changed += OnGameChanged;
    }

    public async Task<CommunityResult<GameDataSnapshot>?> RefreshMainAsync()
    {
        try
        {
            if (MainAccount.Find(accounts.GetAll()) is not { LoginExpired: false } main)
            {
                return null;
            }

            return await refresher.RefreshAsync(main);
        }
        catch (Exception e)
        {
            Debug.WriteLine($"[汐音·账号信息] 游戏退出后刷新失败：{e.GetType().Name}");
            return null;
        }
    }

    private void OnGameChanged(object? sender, GameEvent e)
    {
        if (e.Kind == GameEventKind.Stopped)
        {
            _ = RefreshMainAsync();
        }
    }
}
