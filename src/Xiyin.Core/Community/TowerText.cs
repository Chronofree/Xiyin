using System.Globalization;

namespace Xiyin.Core.Community;

public static class TowerText
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // 最新一期还没结束才算“本期”
    public static bool IsCurrent(IReadOnlyList<TowerPeriod> periods, int index, DateTimeOffset now) =>
        index == 0 && periods.Count > 0 && periods[0].EndAt > now;

    // “11月23日结束”，本期加“ · 本期”
    public static string PeriodLabel(DateTimeOffset endAt, bool current, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(endAt, zone);
        var label = $"{local.Month}月{local.Day}日结束";
        return current ? label + " · 本期" : label;
    }

    // “11月23日 04:00 结束 · 剩余 2 天 · 更新于 14:37”
    public static string Caption(DateTimeOffset endAt, DateTimeOffset fetchedAt, DateTimeOffset now, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(endAt, zone);
        var parts = new List<string> { $"{local.Month}月{local.Day}日 {local.ToString("HH:mm", Invariant)} 结束" };
        if (CommunityOverview.Remaining(endAt, now) is { Length: > 0 } remaining)
        {
            parts.Add(remaining);
        }

        parts.Add(CommunityOverview.UpdatedText(fetchedAt, now, zone));
        return string.Join(" · ", parts);
    }

    public static string Number(int value) => value.ToString("N0", Invariant);

    public static string Stars(int star, int maxStar) => $"{star}/{maxStar}";

    public static string Floor(int floor) => $"第 {floor} 层";

    // 稳态协议只有一轮
    public static string MatrixMode(MatrixMode mode) =>
        mode.Id == 0
            ? $"首领 {mode.PassBoss}/{mode.BossCount}"
            : $"第 {mode.Round} 轮 · 首领 {mode.PassBoss}/{mode.BossCount}";

    public static string MatrixTeam(MatrixTeam team) => $"第 {team.Round} 轮 · 首领 {team.PassBoss}/{team.BossCount}";

    public static string Reward(MatrixData data) => $"{data.Reward}/{data.TotalReward}";

    public static string SlashScore(SlashDifficulty difficulty) => $"{Number(difficulty.Score)} / {Number(difficulty.MaxScore)}";

    public static string Half(int index) => index == 0 ? "上半" : "下半";
}
