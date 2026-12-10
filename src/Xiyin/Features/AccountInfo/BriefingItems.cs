using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Media;
using Xiyin.Core.Community;

namespace Xiyin.Features.AccountInfo;

// 一种资源：图标、总数、比上期、来源分布
public sealed partial class BriefingResourceItem : ObservableObject, IIconItem
{
    public BriefingResourceItem(BriefingResourceInfo info, BriefingResource resource)
    {
        Name = info.Name;
        ShortName = BriefingText.ShortName(info.Type);
        IconUrl = info.IconUrl;
        TotalText = BriefingText.Number(resource.Total);
        IncreaseText = BriefingText.Increase(resource.Increase);

        var max = resource.Sources.Count > 0 ? resource.Sources.Max(s => s.Count) : 0;
        Sources = resource.Sources
            .Where(s => s.Count > 0)
            .Select(s => new BriefingSourceItem(s.Name, s.Count, max))
            .ToList();
    }

    // 只在悬停提示里显示
    public string Name { get; }

    public string ShortName { get; }

    public string IconUrl { get; }

    public string TotalText { get; }

    public string IncreaseText { get; }

    public bool HasIncrease => IncreaseText.Length > 0;

    public IReadOnlyList<BriefingSourceItem> Sources { get; }

    public bool ShowNoSource => Sources.Count == 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPlaceholder))]
    public partial ImageSource? Icon { get; set; }

    public bool ShowPlaceholder => Icon is null;
}

// 一个来源：名称、数量、分布条
public sealed class BriefingSourceItem(string name, long count, long max)
{
    public string Name { get; } = name;

    public string CountText { get; } = BriefingText.Number(count);

    public double Percent { get; } = BriefingText.Percent(count, max);
}
