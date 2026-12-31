namespace Xiyin.Core.Community;

// 每日数据多久以内可以用来看待办
internal static class DailySnapshotAge
{
    // 太旧时先不弹提示，等刷新后再看
    public static readonly TimeSpan Remind = TimeSpan.FromMinutes(30);

    // 再旧就不列出，可能早就做完了
    public static readonly TimeSpan List = TimeSpan.FromDays(1);

    public static (DailyData Data, bool CanRemind)? Read(GameDataSnapshot snapshot, DateTimeOffset now) =>
        snapshot is { Daily: { } daily, DailyAt: { } at } && now - at <= List
            ? (daily, now - at <= Remind)
            : null;
}
