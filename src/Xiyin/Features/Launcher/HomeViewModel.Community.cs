using CommunityToolkit.Mvvm.ComponentModel;
using Xiyin.Core.Community;
using Xiyin.Core.Game;

namespace Xiyin.Features.Launcher;

// 主页的社区数据：主账号的结晶波片，签到和深塔提示
public sealed partial class HomeViewModel
{
    private CommunityAccount? _mainAccount;

    private GameDataSnapshot? _mainSnapshot;

    // 这次进入主页已经弹过签到失败提示
    private bool _signNoticeShown;

    // 自动签到失败、深塔快结束的提示：点击跳到账号信息页
    public event EventHandler<Notice>? SignNoticeRaised;

    // ===== 主账号的结晶波片 =====

    [ObservableProperty]
    public partial bool ShowCommunityRows { get; set; }

    [ObservableProperty]
    public partial string StaminaText { get; set; } = Unknown;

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
                if (e.Result.IsSuccess && !_signNoticeShown)
                {
                    _ = CheckTowerReminderAsync();
                }
            }
        });
    }

    // ===== 签到和深塔提示 =====

    // 签到失败优先；没有时再看深塔
    private async Task CheckNoticesAsync()
    {
        _signNoticeShown = await CheckSignReportAsync();
        if (!_signNoticeShown)
        {
            await CheckTowerReminderAsync();
        }
    }

    // 深塔快结束：每期每种只提醒一次
    private async Task CheckTowerReminderAsync()
    {
        Notice? notice;
        try
        {
            notice = await Task.Run(towerReminder.Check);
        }
        catch (Exception)
        {
            return;
        }

        if (notice is not null && _dispatcher is not null)
        {
            SignNoticeRaised?.Invoke(this, notice);
        }
    }

    // 有没看过的签到失败报告时提示一次，然后标记为已看；返回是否提示了
    private async Task<bool> CheckSignReportAsync()
    {
        Notice? notice;
        try
        {
            notice = await Task.Run<Notice?>(() =>
            {
                var report = signSettings.GetReport();
                if (report is null || SignMessages.HomeNotice(report) is not { } found)
                {
                    return null;
                }

                signSettings.SetReport(report with { Seen = true });
                return found;
            });
        }
        catch (Exception)
        {
            return false;
        }

        if (notice is not null && _dispatcher is not null)
        {
            SignNoticeRaised?.Invoke(this, notice);
            return true;
        }

        return false;
    }
}
