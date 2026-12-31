using Xiyin.Core.Activity;

namespace Xiyin.Core.Redeem;

public enum RedeemStep
{
    // 还不到时候，不请求
    None,

    FindPreview,

    FindReview,

    ReadOfficial,

    // 先看官方的，没有再统计玩家评论
    ReadPlayers,
}

// 决定现在该查什么，尽量少请求
public static class RedeemPlanner
{
    public static readonly TimeSpan ServerOffset = TimeSpan.FromHours(8);

    // 前瞻最早在版本结束前 14 天，预告还要早几天
    public static readonly TimeSpan Window = TimeSpan.FromDays(16);

    // 开播后最早 40 分钟发回顾
    public static readonly TimeSpan FirstReview = TimeSpan.FromMinutes(40);

    public static readonly TimeSpan Often = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan Seldom = TimeSpan.FromHours(6);

    // 兑换码一般只有两天，过了就不用再查
    public static readonly TimeSpan MaxFollow = TimeSpan.FromDays(3);

    // 不知道版本什么时候结束时，上次前瞻之后隔这么久再找
    private static readonly TimeSpan MinInterval = TimeSpan.FromDays(28);

    // 没有预告时每天在这个时间以后查一次，回顾这时都发了
    private const int DailyHour = 21;

    public static RedeemStep Next(RedeemState state, DateTimeOffset? versionEnd, DateTimeOffset now)
    {
        if (state.ReviewAt is { } review && now - review <= MaxFollow && state.Codes is not { IsOfficial: true })
        {
            if (!IsDue(state.LastCheckAt, review, now))
            {
                return RedeemStep.None;
            }

            return Day(now) == Day(review) || state.Codes is not null ? RedeemStep.ReadOfficial : RedeemStep.ReadPlayers;
        }

        if (state.StartsAt is { } start && !(state.ReviewAt >= start) && now <= start + MaxFollow)
        {
            return now >= start + FirstReview && IsDue(state.LastCheckAt, start, now) ? RedeemStep.FindReview : RedeemStep.None;
        }

        return IsInWindow(state.ReviewAt, versionEnd, now) && !(state.LastCheckAt >= LastDailyCheck(now) && state.LastCheckAt <= now)
            ? RedeemStep.FindPreview
            : RedeemStep.None;
    }

    // 最多活动共同的结束日期就是版本结束的日子
    public static DateTimeOffset? VersionEnd(ActivityData? data) =>
        data?.Events
            .GroupBy(e => Day(e.EndAt))
            .OrderByDescending(g => g.Count())
            .ThenByDescending(g => g.Key)
            .Select(g => (DateTimeOffset?)g.Max(e => e.EndAt))
            .FirstOrDefault();

    public static DateOnly Day(DateTimeOffset time) => DateOnly.FromDateTime(time.ToOffset(ServerOffset).DateTime);

    // 当天查得勤，之后很久才查一次；过了 0 点马上可以查
    private static bool IsDue(DateTimeOffset? last, DateTimeOffset day, DateTimeOffset now)
    {
        if (last is not { } at || at > now)
        {
            return true;
        }

        return Day(now) == Day(day)
            ? now - at >= Often
            : now - at >= Seldom || Day(at) <= Day(day);
    }

    private static bool IsInWindow(DateTimeOffset? review, DateTimeOffset? versionEnd, DateTimeOffset now) =>
        versionEnd is { } end && end > now
            ? end - now <= Window && !(review >= end - Window)
            : review is not { } last || now - last > MinInterval;

    private static DateTimeOffset LastDailyCheck(DateTimeOffset now)
    {
        var today = new DateTimeOffset(now.ToOffset(ServerOffset).Date.AddHours(DailyHour), ServerOffset);
        return today <= now ? today : today.AddDays(-1);
    }
}
