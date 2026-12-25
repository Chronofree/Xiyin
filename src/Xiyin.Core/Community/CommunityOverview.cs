using System.Globalization;
using Xiyin.Core.Gacha;

namespace Xiyin.Core.Community;

// 官方图标还没下载好或没有时用的图标，只有概览最上面几项有
public enum OverviewIcon
{
    None,
    Stamina,
    StoredStamina,
    Liveness,
    Radio,
}

public sealed record OverviewTile(
    string Label,
    string Value,
    string Hint = "",
    string? Tooltip = null,
    OverviewIcon Icon = OverviewIcon.None,
    string? ImageUrl = null)
{
    public bool HasHint => Hint.Length > 0;

    public bool HasIcon => Icon != OverviewIcon.None || ImageUrl is not null;
}

public sealed record OverviewSections(
    IReadOnlyList<OverviewTile> Main,
    IReadOnlyList<OverviewTile> Weekly,
    IReadOnlyList<OverviewTile> Towers);

// 概览视图的文字
public static class CommunityOverview
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static OverviewSections Build(DailyData daily, DateTimeOffset now)
    {
        var main = new List<OverviewTile>();
        if (daily.Energy is { } energy)
        {
            var current = StaminaEstimate.Current(energy, now);
            main.Add(new OverviewTile("结晶波片", $"{current}/{energy.Total}", StaminaHint(energy, current, now), Icon: OverviewIcon.Stamina, ImageUrl: energy.ImageUrl));
        }

        if (daily.StoreEnergy is { } store)
        {
            main.Add(new OverviewTile("结晶单质", Progress(store), Icon: OverviewIcon.StoredStamina, ImageUrl: store.ImageUrl));
        }

        if (daily.Liveness is { } liveness)
        {
            main.Add(new OverviewTile("活跃度", Progress(liveness), Icon: OverviewIcon.Liveness, ImageUrl: liveness.ImageUrl));
        }

        if (daily.BattlePassLevel is { } level)
        {
            var week = daily.BattlePassWeek is { } pass ? $"本周 {Progress(pass)}" : "";
            main.Add(new OverviewTile("电台", $"{level} 级", week, Icon: OverviewIcon.Radio));
        }

        var weekly = new List<OverviewTile>();
        AddNamed(weekly, daily.Weekly, "战歌重奏", now);
        AddNamed(weekly, daily.WeeklyRouge, "千道门扉的异想", now);
        AddNamed(weekly, daily.WeeklyFrame, "周度游历", now);

        var towers = new List<OverviewTile>();
        AddTower(towers, daily.Tower, "逆境深塔", now);
        AddTower(towers, daily.NewTower, "终焉矩阵", now);
        AddTower(towers, daily.SlashTower, "冥歌海墟", now);

        return new OverviewSections(main, weekly, towers);
    }

    public static IReadOnlyList<OverviewTile> Boxes(BaseData basic) =>
        basic.TreasureBoxes
            .Concat(basic.PhantomBoxes)
            .Where(b => b.Name.Length > 0)
            .Select(b => new OverviewTile(b.Name, b.Count.ToString(Invariant)))
            .ToList();

    public static string Progress(DailyItem item) =>
        item.Total > 0 ? $"{item.Current}/{item.Total}" : item.Current.ToString(Invariant);

    public static string StaminaHint(DailyItem energy, int current, DateTimeOffset now) =>
        TimeToFull(energy, current, now) switch
        {
            null => "已回满",
            "" => "",
            var left => $"约 {left}后回满",
        };

    // 主页信息卡：“135/240 · 10 小时后满”
    public static string HomeStamina(DailyItem energy, DateTimeOffset now)
    {
        var current = StaminaEstimate.Current(energy, now);
        var value = $"{current}/{energy.Total}";
        return TimeToFull(energy, current, now) switch
        {
            null => $"{value} · 已满",
            "" => value,
            var left => $"{value} · {left}后满",
        };
    }

    // 距回满的时间（“10 小时”“25 分钟”）；已满返回 null，不知道返回空字符串
    private static string? TimeToFull(DailyItem energy, int current, DateTimeOffset now)
    {
        if (current >= energy.Total)
        {
            return null;
        }

        if (energy.ResetAt is not { } full)
        {
            return "";
        }

        var left = full - now;
        if (left <= TimeSpan.Zero)
        {
            return null;
        }

        if (left < TimeSpan.FromHours(1))
        {
            return $"{Math.Max(1, (int)Math.Ceiling(left.TotalMinutes))} 分钟";
        }

        return $"{(int)Math.Round(left.TotalHours, MidpointRounding.AwayFromZero)} 小时";
    }

    public static string Remaining(DateTimeOffset? end, DateTimeOffset now)
    {
        if (end is not { } at || at <= now)
        {
            return "";
        }

        var left = at - now;
        if (left >= TimeSpan.FromDays(1))
        {
            return $"剩余 {(int)left.TotalDays} 天";
        }

        if (left >= TimeSpan.FromHours(1))
        {
            return $"剩余 {(int)left.TotalHours} 小时";
        }

        return $"剩余 {Math.Max(1, (int)Math.Ceiling(left.TotalMinutes))} 分钟";
    }

    public static string UpdatedText(DateTimeOffset at, DateTimeOffset now, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(at, zone);
        var today = TimeZoneInfo.ConvertTime(now, zone);
        var clock = local.ToString("HH:mm", Invariant);
        return local.Date == today.Date
            ? $"更新于 {clock}"
            : $"更新于 {local.Month}月{local.Day}日 {clock}";
    }

    public static string AccountLabel(CommunityAccount account) =>
        $"{account.RoleName} · UID {GachaText.MaskUid(account.RoleId)}";

    private static void AddNamed(List<OverviewTile> list, DailyItem? item, string fallback, DateTimeOffset now)
    {
        if (item is not null)
        {
            var label = item.Name.Length > 0 ? item.Name : fallback;
            list.Add(new OverviewTile(label, Progress(item), Remaining(item.ResetAt, now), ImageUrl: item.ImageUrl));
        }
    }

    // 深塔的名称带区域（如“逆境深塔·深境区”），放在悬停提示里
    private static void AddTower(List<OverviewTile> list, DailyItem? item, string label, DateTimeOffset now)
    {
        if (item is not null)
        {
            var tooltip = item.Name.Length > 0 && item.Name != label ? item.Name : null;
            list.Add(new OverviewTile(label, Progress(item), Remaining(item.ResetAt, now), tooltip, ImageUrl: item.ImageUrl));
        }
    }
}
