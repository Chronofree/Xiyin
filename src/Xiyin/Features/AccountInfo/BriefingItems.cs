using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Media;
using Xiyin.Core.Community;

namespace Xiyin.Features.AccountInfo;

// 一种资源：图标、总数、比上期、来源分布
public sealed partial class BriefingResourceItem(BriefingResourceInfo info) : ObservableObject, IIconItem
{
    public int Type { get; } = info.Type;

    // 只在悬停提示里显示
    public string Name { get; } = info.Name;

    public string ShortName { get; } = BriefingText.ShortName(info.Type);

    public string IconUrl { get; } = info.IconUrl;

    [ObservableProperty]
    public partial string TotalText { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasIncrease))]
    public partial string IncreaseText { get; set; } = "";

    public bool HasIncrease => IncreaseText.Length > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowNoSource))]
    public partial IReadOnlyList<BriefingSourceItem> Sources { get; set; } = Array.Empty<BriefingSourceItem>();

    public bool ShowNoSource => Sources.Count == 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPlaceholder))]
    public partial ImageSource? Icon { get; set; }

    public bool ShowPlaceholder => Icon is null;

    // 换成另一期的内容；分布条从同名来源原来的长度开始变
    public void Show(BriefingResource resource)
    {
        TotalText = BriefingText.Number(resource.Total);
        IncreaseText = BriefingText.Increase(resource.Increase);

        var previous = Sources;
        var max = resource.Sources.Count > 0 ? resource.Sources.Max(s => s.Count) : 0;
        Sources = resource.Sources
            .Where(s => s.Count > 0)
            .Select(s => new BriefingSourceItem(s.Name, s.Count, max, previous.FirstOrDefault(p => p.Name == s.Name)?.Fill ?? 0))
            .ToList();
    }
}

// 一个来源：名称、数量、分布条
public sealed class BriefingSourceItem(string name, long count, long max, double fillFrom)
{
    public string Name { get; } = name;

    public string CountText { get; } = BriefingText.Number(count);

    // 分布条的长度，0 到 1
    public double Fill { get; } = BriefingText.Percent(count, max) / 100;

    public double FillFrom { get; } = fillFrom;
}
