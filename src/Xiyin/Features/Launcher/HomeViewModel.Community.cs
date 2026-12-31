using CommunityToolkit.Mvvm.ComponentModel;
using Xiyin.Core.Community;
using Xiyin.Core.Home;

namespace Xiyin.Features.Launcher;

// 主页的社区数据：主账号的结晶波片，以及签到失败和待办的提示
public sealed partial class HomeViewModel
{
    private CommunityAccount? _mainAccount;

    private GameDataSnapshot? _mainSnapshot;

    // 签到失败和待办的提示
    public event EventHandler<HomeNotice>? ReminderRaised;

    // ===== 主账号的结晶波片 =====

    [ObservableProperty]
    public partial bool ShowCommunityRows { get; set; }

    [ObservableProperty]
    public partial string StaminaText { get; set; } = Unknown;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StaminaStateName))]
    public partial bool IsStaminaFull { get; set; }

    public string StaminaStateName => IsStaminaFull ? "StaminaFull" : "StaminaNormal";

    // 结晶波片官方图标的地址
    [ObservableProperty]
    public partial string? StaminaImageUrl { get; set; }

    // 悬停提示：多久回满
    [ObservableProperty]
    public partial string StaminaHint { get; set; } = "";

    private async Task LoadCommunityAsync(bool refreshIfStale)
    {
        CommunityAccount? account;
        GameDataSnapshot? snapshot;
        try
        {
            (account, snapshot) = await Task.Run(() =>
            {
                var main = MainAccount.Find(communityAccounts.GetAll());
                return (main, main is null ? null : communityData.GetCached(main));
            });
        }
        catch (Exception)
        {
            return;
        }

        if (_dispatcher is null)
        {
            return;
        }

        _mainAccount = account;
        _mainSnapshot = snapshot;
        ApplyCommunity();

        if (refreshIfStale && account is not null)
        {
            _ = Task.Run(() => refresher.RefreshIfStaleAsync(account));
        }
    }

    // 没有账号或还没有数据时不显示
    private void ApplyCommunity()
    {
        if (_mainSnapshot?.Daily is not { Energy: { } energy })
        {
            ShowCommunityRows = false;
            return;
        }

        var now = time.GetUtcNow();
        var current = StaminaEstimate.Current(energy, now);
        StaminaText = $"{current}/{energy.Total}";
        IsStaminaFull = energy.Total > 0 && current >= energy.Total;
        StaminaImageUrl = energy.ImageUrl;
        StaminaHint = CommunityOverview.StaminaHint(energy, current, now) is { Length: > 0 } hint ? hint : "结晶波片";
        ShowCommunityRows = true;
    }

    private void OnRefreshChanged(object? sender, GameDataRefreshEvent e)
    {
        if (e.Result is null)
        {
            return;
        }

        _dispatcher?.TryEnqueue(() =>
        {
            if (_mainAccount is { } main && CommunityViewSettings.KeyOf(main) == e.AccountKey)
            {
                _ = LoadCommunityAsync(refreshIfStale: false);
                _ = RefreshTodosAsync();
                if (e.Result.IsSuccess)
                {
                    _ = CheckRemindersAsync(homeNotices.OnRefreshed);
                }
            }
        });
    }

    // ===== 签到失败和待办的提示 =====

    private async Task RefreshActivitiesAsync()
    {
        if (await Task.Run(() => activities.RefreshIfStaleAsync()) && _dispatcher is not null)
        {
            _ = RefreshTodosAsync();
            await CheckRemindersAsync(homeNotices.OnRefreshed);
        }

        // 要用活动数据推算时间，所以放在后面
        await RefreshRedeemAsync();
    }

    private async Task CheckRemindersAsync(Func<HomeNotice?> check)
    {
        var notice = await Task.Run(check);
        if (notice is not null && _dispatcher is not null)
        {
            ReminderRaised?.Invoke(this, notice);
        }
    }
}
