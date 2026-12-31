using System.Globalization;
using System.Text.RegularExpressions;

namespace Xiyin.Core.Redeem;

// 统计玩家评论里的兑换码：同一个人只算一次。玩家 ID 只在这里用来去重，不保存也不写日志
public sealed partial class RedeemVotes(DateTimeOffset reviewAt, IEnumerable<string> excluded)
{
    public const int MinPeople = 3;
    public const int MaxCodes = 3;

    // 长期通用的
    private const string PermanentCode = "MINGCHAO666";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // 前后不能连着字母、数字和网址里的符号
    [GeneratedRegex("(?<![A-Za-z0-9_/.])[A-Z][A-Z0-9]{5,23}(?![A-Za-z0-9_/.])")]
    private static partial Regex CodePattern();

    // “11月8日23:59”“11.8 23:59”
    [GeneratedRegex(@"(\d{1,2})\s*[月.]\s*(\d{1,2})\s*日?\D{0,6}(\d{1,2})\s*[:：]\s*(\d{2})")]
    private static partial Regex ExpiryPattern();

    private readonly HashSet<string> _excluded = [.. excluded, PermanentCode];
    private readonly Dictionary<string, HashSet<string>> _codes = [];
    private readonly Dictionary<DateTimeOffset, HashSet<string>> _expiries = [];

    public bool IsEnough => Winners().Count >= MaxCodes;

    public void Add(RedeemComment comment)
    {
        var codes = CodePattern().Matches(comment.Text).Select(m => m.Value).Where(c => !_excluded.Contains(c)).ToHashSet();
        foreach (var code in codes)
        {
            Count(_codes, code, comment.UserId);
        }

        if (codes.Count == 0)
        {
            return;
        }

        foreach (Match match in ExpiryPattern().Matches(comment.Text))
        {
            if (ReadExpiry(match) is { } expiry)
            {
                Count(_expiries, expiry, comment.UserId);
            }
        }
    }

    // 人数不够时返回 null
    public RedeemCodes? Result()
    {
        var codes = Winners();
        if (codes.Count == 0)
        {
            return null;
        }

        var expiry = _expiries.OrderByDescending(e => e.Value.Count).ThenBy(e => e.Key).Select(e => (DateTimeOffset?)e.Key).FirstOrDefault();
        return new RedeemCodes(codes, expiry ?? RedeemParser.EstimateExpiry(reviewAt), IsOfficial: false, IsEstimated: expiry is null);
    }

    private List<string> Winners() =>
        _codes.Where(c => c.Value.Count >= MinPeople)
            .OrderByDescending(c => c.Value.Count)
            .ThenBy(c => c.Key, StringComparer.Ordinal)
            .Take(MaxCodes)
            .Select(c => c.Key)
            .ToList();

    // 评论里不写年份；只认前瞻之后一周内的，其他的是别的时间
    private DateTimeOffset? ReadExpiry(Match match)
    {
        var parts = Enumerable.Range(1, 4).Select(i => int.Parse(match.Groups[i].ValueSpan, Invariant)).ToList();
        var year = RedeemPlanner.Day(reviewAt).Year;
        return new[] { year, year + 1 }
            .Select(y => RedeemParser.CreateTime(y, parts[0], parts[1], parts[2], parts[3]))
            .FirstOrDefault(t => t > reviewAt && t <= reviewAt.AddDays(7));
    }

    private static void Count<TKey>(Dictionary<TKey, HashSet<string>> votes, TKey key, string userId)
        where TKey : notnull
    {
        if (!votes.TryGetValue(key, out var people))
        {
            votes[key] = people = [];
        }

        people.Add(userId);
    }
}
