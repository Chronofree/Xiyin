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
        Name = stats.Pool.DisplayName;
        FullName = stats.Pool.ShortName is null ? null : stats.Pool.Name;
        Description = GachaText.PoolDescription(stats);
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

    // 名称是简写时，悬停显示完整名称
    public string? FullName { get; }

    // 读屏用
    public string Description { get; }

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

// 有头像或图标的五星；图标加载前显示名称首字
public abstract partial class GachaIconItem : ObservableObject
{
    public required string Name { get; init; }

    public string ItemType { get; init; } = "";

    public string Initial => Name.Length > 0 ? Name[..1] : "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowInitial), nameof(ShowPortrait), nameof(ShowSquare), nameof(ShowAvatar))]
    public partial ImageSource? Icon { get; set; }

    public GachaIconShape IconShape { get; private set; }

    public bool ShowInitial => Icon is null;

    public bool ShowPortrait => Icon is not null && IconShape == GachaIconShape.Portrait;

    public bool ShowSquare => Icon is not null && IconShape == GachaIconShape.Square;

    public bool ShowAvatar => Icon is not null && IconShape == GachaIconShape.Avatar;

    public void SetIcon(ImageSource icon, GachaIconShape shape)
    {
        IconShape = shape;
        Icon = icon;
    }
}

// 总览里五星记录的一行
public sealed partial class FiveStarRow : GachaIconItem
{
    public bool IsPending { get; init; }

    public bool IsFiveStar => !IsPending;

    public bool IsLost { get; init; }

    public bool IsGuaranteed { get; init; }

    public bool IsExcluded { get; init; }

    public required string PullsText { get; init; }

    // “已垫”写距保底还差几抽
    public string DateText { get; init; } = "";

    public required string Tooltip { get; init; }

    // 抽数条的长度，0 到 1
    public double Fill { get; init; }

    // 欧气值，0 到 1；不评价时为 null
    public double? Luck { get; init; }

    // 只写出最欧和最非的
    public bool IsLuckiest => Luck is { } luck && GachaLuck.TierOf(luck) == LuckTier.Luckiest;

    public bool IsUnluckiest => Luck is { } luck && GachaLuck.TierOf(luck) == LuckTier.Unluckiest;

    // 抽数条的颜色，由页面按深浅色设置；null 时用主题色
    [ObservableProperty]
    public partial Brush? BarBrush { get; set; }

    // 切换卡池前同一行的长度
    public double FillFrom { get; private set; }

    public double BarOpacity => IsPending ? 0.5 : IsExcluded ? 0.35 : 1;

    public double PullsOpacity => IsExcluded ? 0.5 : 1;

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
                DateText = GachaText.ToPity(stats),
                Tooltip = $"距上一个五星已抽 {stats.SinceFiveStar} 次",
                Fill = stats.PityProgress,
            });
        }

        for (var i = stats.FiveStars.Count - 1; i >= 0; i--)
        {
            var pull = stats.FiveStars[i];
            var luck = GachaLuck.Rate(stats.Pool, pull);
            rows.Add(new FiveStarRow
            {
                Name = pull.Record.Name,
                ItemType = pull.Record.ItemType,
                IsLost = pull.Result == FiftyFiftyResult.Lost,
                IsGuaranteed = pull.Result == FiftyFiftyResult.Guaranteed,
                IsExcluded = pull.Excluded,
                PullsText = GachaText.Count(pull.Pulls),
                DateText = GachaText.ShortDate(pull.Record.Time, now),
                Tooltip = GachaText.FiveStarTooltip(pull)
                    + (pull.Excluded ? " · 不计入统计" : "")
                    + (luck is { } score ? " · " + GachaText.LuckNote(score) : ""),
                Luck = luck,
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

// 五星页的一张卡片
public sealed partial class CollectedItem : GachaIconItem
{
    public bool IsWeapon { get; init; }

    public bool IsCharacter => !IsWeapon;

    public required string CountText { get; init; }

    // 抽到 2 次以上的更醒目
    public bool IsRepeated { get; init; }

    public bool IsSingle => !IsRepeated;

    public required string Tooltip { get; init; }

    public static CollectedItem Create(CollectedFiveStar item) => new()
    {
        Name = item.Name,
        ItemType = item.ItemType,
        IsWeapon = item.IsWeapon,
        CountText = GachaText.Count(item.Draws.Count),
        IsRepeated = item.Draws.Count > 1,
        Tooltip = GachaText.CollectionTooltip(item),
    };
}

// 五星页的一组：角色或武器
public sealed class CollectedSection(string title, IReadOnlyList<CollectedFiveStar> items)
{
    public string Title { get; } = title;

    public string Summary { get; } = GachaText.CollectionSummary(items);

    public IReadOnlyList<CollectedItem> Items { get; } = items.Select(CollectedItem.Create).ToList();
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

    // “手动”或“模拟”，官方记录为空
    public string SourceText { get; } = GachaText.SourceTag(row.Record.Source);

    public bool IsCompleted { get; } = row.Record.Source != GachaRecordSource.Official;

    // 自动补齐的压暗一些
    public double RowOpacity { get; } = row.Record.Source == GachaRecordSource.Simulated ? 0.75 : 1;
}