using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Media;
using Xiyin.Core.Community;

namespace Xiyin.Features.AccountInfo;

public interface IIconItem
{
    string IconUrl { get; }

    ImageSource? Icon { get; set; }
}

// 本月签到日历的一格
public sealed partial class SignRewardItem(SignCalendarCell cell) : ObservableObject, IIconItem
{
    public string DayText { get; } = $"第 {cell.Day} 天";

    public string Name { get; } = cell.Name;

    public string CountText { get; } = $"×{cell.Count}";

    public string Tooltip { get; } = $"第 {cell.Day} 天：{cell.Name} ×{cell.Count}";

    public string IconUrl { get; } = cell.IconUrl;

    public bool Signed { get; } = cell.Signed;

    public bool IsToday { get; } = cell.IsToday;

    // 已签的格子变淡
    public double ContentOpacity => Signed ? 0.45 : 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPlaceholder))]
    public partial ImageSource? Icon { get; set; }

    public bool ShowPlaceholder => Icon is null;
}

// 物品统计的一行
public sealed partial class SignTotalItem(SignItemTotal total) : ObservableObject, IIconItem
{
    public string Name { get; } = total.Name;

    public string CountText { get; } = total.Count.ToString("N0", CultureInfo.InvariantCulture);

    public string IconUrl { get; } = total.IconUrl;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPlaceholder))]
    public partial ImageSource? Icon { get; set; }

    public bool ShowPlaceholder => Icon is null;
}
