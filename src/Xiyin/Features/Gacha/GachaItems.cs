using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Media;
using Xiyin.Core.Gacha;

namespace Xiyin.Features.Gacha;

public sealed partial class PoolCardItem
{
    private readonly Action<PoolCardItem> _select;

    public PoolCardItem(GachaPoolStats stats, Action<PoolCardItem> select)
    {
        _select = select;
        Type = stats.Pool.Type;
        Name = stats.Pool.Name;
        SinceText = GachaText.Count(stats.SinceFiveStar);
        PityText = $"/{stats.Pool.FiveStarPity}";
        Hint = GachaText.PoolHint(stats);
        IsGuaranteedNext = stats.NextIsGuaranteed;
        SkipsFirstFiveStar = stats.SkipsFirstFiveStar;
        PityProgress = stats.PityProgress;
    }

    [RelayCommand]
    private void Select() => _select(this);

    public int Type { get; }

    public string Name { get; }

    public string SinceText { get; }

    public string PityText { get; }

    public string Hint { get; }

    public bool IsGuaranteedNext { get; }

    public bool IsNotGuaranteedNext => !IsGuaranteedNext;

    public bool SkipsFirstFiveStar { get; }

    // 0 到 1
    public double PityProgress { get; }

    public bool IsSelected { get; set; }
}

// 五星记录的一行；图标加载前显示名称首字
public sealed partial class FiveStarRow : ObservableObject
{
    public required string Name { get; init; }

    public string ItemType { get; init; } = "";

    public string Initial { get; init; } = "";

    public bool IsPending { get; init; }

    public bool IsFiveStar => !IsPending;

    public bool IsLost { get; init; }

    public bool IsGuaranteed { get; init; }

    public bool IsExcluded { get; init; }

    public required string PullsText { get; init; }

    public string DateText { get; init; } = "";

    public required string Tooltip { get; init; }

    // 抽数条的长度，0 到 1
    public double Fill { get; init; }

    // 切换卡池前同一行的长度
    public double FillFrom { get; private set; }

    public double BarOpacity => IsPending ? 0.5 : IsExcluded ? 0.35 : 1;

    public double PullsOpacity => IsExcluded ? 0.5 : 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowInitial), nameof(ShowPortrait), nameof(ShowSquare), nameof(ShowAvatar))]
    public partial ImageSource? Icon { get; set; }

    public GachaIconShape IconShape { get; private set; }

    public bool ShowInitial => IsFiveStar && Icon is null;

    public bool ShowPortrait => Icon is not null && IconShape == GachaIconShape.Portrait;

    public bool ShowSquare => Icon is not null && IconShape == GachaIconShape.Square;

    public bool ShowAvatar => Icon is not null && IconShape == GachaIconShape.Avatar;

    public void SetIcon(ImageSource icon, GachaIconShape shape)
    {
        IconShape = shape;
        Icon = icon;
    }

    // previous：现在显示的各行，抽数条从它们的长度开始变
    public static IReadOnlyList<FiveStarRow> Build(GachaPoolStats stats, DateTimeOffset now, IReadOnlyList<FiveStarRow> previous)
    {
        var rows = new List<FiveStarRow>(stats.FiveStars.Count + 1);

        if (stats.SinceFiveStar > 0)
        {
            rows.Add(new FiveStarRow
            {
                Name = "已垫",
                IsPending = true,
                PullsText = GachaText.Count(stats.SinceFiveStar),
                Tooltip = $"距上一个五星已抽 {stats.SinceFiveStar} 次",
                Fill = stats.PityProgress,
            });
        }

        for (var i = stats.FiveStars.Count - 1; i >= 0; i--)
        {
            var pull = stats.FiveStars[i];
            var name = pull.Record.Name;
            rows.Add(new FiveStarRow
            {
                Name = name,
                ItemType = pull.Record.ItemType,
                Initial = name.Length > 0 ? name[..1] : "",
                IsLost = pull.Result == FiftyFiftyResult.Lost,
                IsGuaranteed = pull.Result == FiftyFiftyResult.Guaranteed,
                IsExcluded = pull.Excluded,
                PullsText = GachaText.Count(pull.Pulls),
                DateText = GachaText.ShortDate(pull.Record.Time, now),
                Tooltip = pull.Excluded ? GachaText.FiveStarTooltip(pull) + " · 不计入统计" : GachaText.FiveStarTooltip(pull),
                Fill = stats.Fraction(pull.Pulls),
            });
        }

        for (var i = 0; i < Math.Min(rows.Count, previous.Count); i++)
        {
            rows[i].FillFrom = previous[i].Fill;
        }

        return rows;
    }
}

public sealed class RecordRowItem(GachaRecordRow row, string poolName)
{
    public string TimeText { get; } = GachaText.RecordTime(row.Record.Time);

    public string Name { get; } = row.Record.Name;

    public string ItemType { get; } = row.Record.ItemType;

    public string PoolName { get; } = poolName;

    public string PityText { get; } = GachaText.Count(row.Pity);

    public bool IsFiveStar { get; } = row.Record.Rank >= 5;

    public bool IsFourStar { get; } = row.Record.Rank == 4;

    public bool IsThreeStar { get; } = row.Record.Rank <= 3;
}