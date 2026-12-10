namespace Xiyin.Core.Community;

public sealed record SignReward(int Day, string Name, int Count, string IconUrl);

public sealed record SignStatus(bool SignedToday, int SignedDays, int MissedDays, IReadOnlyList<SignReward> Rewards);

public sealed record SignRecord(string OrderCode, string GoodsId, string Name, int Count, string IconUrl, DateTimeOffset Time, int Type);

public enum SignInOutcome
{
    Signed,

    AlreadySigned,
}
