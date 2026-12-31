using CommunityToolkit.Mvvm.ComponentModel;
using Xiyin.Core.Logging;
using Xiyin.Core.Redeem;
using Xiyin.Core.Todo;

namespace Xiyin.Features.Launcher;

// 待办列表最上面的前瞻兑换码
public sealed partial class HomeViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRedeem), nameof(CanFoldRedeem), nameof(IsRedeemOpen))]
    public partial IReadOnlyList<RedeemRow> RedeemRows { get; set; } = [];

    // 全部标记后才能收起
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRedeemCodes), nameof(RedeemTitle), nameof(RedeemGlyph))]
    public partial bool IsRedeemFolded { get; set; }

    // 正在播放收起的动画，兑换码先留着
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRedeemCodes))]
    public partial bool IsRedeemFolding { get; set; }

    // 有多个账号时写主账号的角色名
    [ObservableProperty]
    public partial string RedeemRole { get; set; } = "";

    [ObservableProperty]
    public partial string RedeemTime { get; set; } = "";

    [ObservableProperty]
    public partial string RedeemTip { get; set; } = "";

    [ObservableProperty]
    public partial bool IsRedeemFromPlayers { get; set; }

    public bool HasRedeem => RedeemRows.Count > 0;

    public bool CanFoldRedeem => HasRedeem && RedeemRows.All(r => r.IsUsed);

    // 还有没标记的，剩余时间用金色
    public bool IsRedeemOpen => !CanFoldRedeem;

    public bool ShowRedeemCodes => !IsRedeemFolded || IsRedeemFolding;

    public string RedeemTitle => IsRedeemFolded ? "前瞻兑换码 已全部兑换" : "前瞻兑换码";

    public string RedeemGlyph => IsRedeemFolded ? "\uE76C" : "\uE70D";

    // 打开列表之前：全部标记过的收起
    public void PrepareRedeem()
    {
        IsRedeemFolded = CanFoldRedeem;
        foreach (var row in RedeemRows)
        {
            row.IsHovered = false;
            row.Result = "";
        }
    }

    // 没存上返回 false
    public async Task<bool> SetRedeemUsedAsync(RedeemRow row, bool used)
    {
        try
        {
            await Task.Run(() => redeem.SetUsed(row.Code, used));
        }
        catch (Exception e)
        {
            Log.Warning("兑换码", "保存已兑换标记失败", e);
            return false;
        }

        row.IsUsed = used;
        OnPropertyChanged(nameof(CanFoldRedeem));
        OnPropertyChanged(nameof(IsRedeemOpen));
        await RefreshTodosAsync();
        return true;
    }

    // 每分钟看一次，到时间才请求
    private async Task RefreshRedeemAsync()
    {
        if (_dispatcher is null)
        {
            return;
        }

        try
        {
            if (await Task.Run(() => redeem.RefreshIfDueAsync()))
            {
                await RefreshTodosAsync();
            }
        }
        catch (Exception e)
        {
            Log.Warning("兑换码", "检查失败", e);
        }
    }

    private void ApplyRedeem(RedeemList? list)
    {
        var items = list?.Items ?? [];
        if (!RedeemRows.Select(r => new RedeemItem(r.Code, r.IsUsed)).SequenceEqual(items))
        {
            RedeemRows = items.Select(i => new RedeemRow(i.Code, i.IsUsed)).ToList();
            IsRedeemFolded = IsRedeemFolded && CanFoldRedeem;
        }

        if (list is not null)
        {
            RedeemRole = list.RoleName;
            RedeemTime = TodoText.RedeemTime(list, time.GetUtcNow());
            RedeemTip = TodoText.RedeemTip(list, time.LocalTimeZone);
            IsRedeemFromPlayers = !list.IsOfficial;
        }
    }
}
