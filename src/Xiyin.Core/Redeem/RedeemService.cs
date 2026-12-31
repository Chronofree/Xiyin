using Xiyin.Core.Activity;
using Xiyin.Core.Community;
using Xiyin.Core.Logging;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Redeem;

public sealed record RedeemItem(string Code, bool IsUsed);

// RoleName：标记属于哪个角色，只有一个账号或没有账号时为空
public sealed record RedeemList(
    IReadOnlyList<RedeemItem> Items, DateTimeOffset ExpiresAt, bool IsOfficial, bool IsEstimated, string RoleName = "")
{
    public int UnusedCount => Items.Count(i => !i.IsUsed);
}

public interface IRedeemService
{
    // 没过期的兑换码，没有时为 null
    RedeemList? Get();

    // 按主账号分别保存
    void SetUsed(string code, bool used);

    // 到时间才请求；返回兑换码是否变了
    Task<bool> RefreshIfDueAsync();
}

public sealed class RedeemService(
    IRedeemApi api,
    IActivityService activities,
    ICommunityAccountStore accounts,
    ISettingStore settings,
    TimeProvider time,
    TimeSpan? pageGap = null) : IRedeemService
{
    private const string Category = "兑换码";
    private const int MaxCommentPages = 4;
    private const int KeepPast = 30;

    // 汐音开始支持之前的，统计玩家评论时排除
    private static readonly string[] KnownPast =
    [
        "MECHANISMCITY", "INTOTHEFOG", "REUNION",
        "HEARTOFSWORD", "ETERNALFLAME", "THEANSWER",
        "FALLINGSANCTUM", "FINDSENTINEL", "WAKINGMOON",
        "TRAINOFSOULS", "BLOOMINGFLOWERS", "SCHOOLLIFE",
        "NEWFEDERATION", "CHAPTEROFTHEYEAR", "MECHREADY",
    ];

    private readonly Lock _lock = new();
    private readonly TimeSpan _pageGap = pageGap ?? TimeSpan.FromSeconds(1);
    private bool _running;

    public RedeemList? Get()
    {
        var state = Load();
        if (state.Codes is not { } codes || codes.ExpiresAt <= time.GetUtcNow())
        {
            return null;
        }

        var all = accounts.GetAll();
        var main = MainAccount.Find(all);
        return new RedeemList(
            codes.Codes.Select(c => new RedeemItem(c, state.Used.Contains(UsedKey(main, c)))).ToList(),
            codes.ExpiresAt,
            codes.IsOfficial,
            codes.IsEstimated,
            all.Count > 1 ? main?.RoleName ?? "" : "");
    }

    public void SetUsed(string code, bool used)
    {
        var key = UsedKey(MainAccount.Find(accounts.GetAll()), code);
        Update(state => state with
        {
            Used = used ? state.Used.Append(key).Distinct().ToList() : state.Used.Where(k => k != key).ToList(),
        });
    }

    public async Task<bool> RefreshIfDueAsync()
    {
        var now = time.GetUtcNow();
        RedeemStep step;
        lock (_lock)
        {
            step = _running ? RedeemStep.None : RedeemPlanner.Next(Load(), RedeemPlanner.VersionEnd(activities.Get()), now);
            if (step == RedeemStep.None)
            {
                return false;
            }

            // 先记下时间：失败、中途退出也算一次
            _running = true;
            Save(Load() with { LastCheckAt = now });
        }

        try
        {
            var before = Load().Codes;
            await RunAsync(step, now);
            return !IsSame(before, Load().Codes);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            Log.Warning(Category, "读取失败", e);
            return false;
        }
        finally
        {
            lock (_lock)
            {
                _running = false;
            }
        }
    }

    private async Task RunAsync(RedeemStep step, DateTimeOffset now)
    {
        if (step == RedeemStep.FindPreview && await SearchAsync(now))
        {
            step = RedeemStep.FindReview;
        }

        if (step == RedeemStep.FindReview
            && await FindReviewAsync() is { } review
            && now - review <= RedeemPlanner.MaxFollow)
        {
            step = RedeemPlanner.Day(review) == RedeemPlanner.Day(now) ? RedeemStep.ReadOfficial : RedeemStep.ReadPlayers;
        }

        if (step is RedeemStep.ReadOfficial or RedeemStep.ReadPlayers
            && !await ReadOfficialAsync()
            && step == RedeemStep.ReadPlayers)
        {
            await ReadPlayersAsync();
        }
    }

    // 找预告里的开播时间；返回要不要接着找回顾
    private async Task<bool> SearchAsync(DateTimeOffset now)
    {
        var posts = RedeemParser.ReadSearch(await api.SearchAsync()) ?? [];
        var preview = Newest(posts.Where(RedeemParser.IsPreview));
        var review = Newest(posts.Where(RedeemParser.IsReview));
        var state = Load();
        var start = preview is not null && preview.Id != state.PreviewPostId ? await ReadStartAsync(preview) : null;
        if (start is { } at && now <= at + RedeemPlanner.MaxFollow)
        {
            Update(s => s with { StartsAt = at });
            Log.Info(Category, $"前瞻时间：{at:yyyy-MM-dd HH:mm}");
            return now >= at + RedeemPlanner.FirstReview;
        }

        // 预告没读到，但回顾已经发了；记下来，同一篇只找一次
        if (review is null || review.Id == state.ReviewPostId)
        {
            Log.Info(Category, "没有新的前瞻预告");
            return false;
        }

        Update(s => s with { ReviewPostId = review.Id });
        return true;
    }

    // 标题里有时间的直接用；没有的再读一次正文，每篇只读一次
    private async Task<DateTimeOffset?> ReadStartAsync(RedeemPost preview)
    {
        var start = RedeemParser.ReadStart(preview.Title)
            ?? RedeemParser.ReadStart(RedeemParser.ReadPostText(await api.PostAsync(preview.Id)) ?? "");
        Update(state => state with { PreviewPostId = preview.Id });
        return start;
    }

    private async Task<DateTimeOffset?> FindReviewAsync()
    {
        var start = Load().StartsAt;
        var review = RedeemParser.ReadList(await api.ListAsync())?
            .Where(p => RedeemParser.IsReview(p) && p.At is not null && (start is null || p.At >= start))
            .MaxBy(p => p.At);
        if (review?.At is not { } at)
        {
            Log.Info(Category, "还没有前瞻回顾");
            return null;
        }

        Update(state => state with { ReviewPostId = review.Id, ReviewAt = at, Codes = null, Used = [] });
        return at;
    }

    // 编号越大发得越晚
    private static RedeemPost? Newest(IEnumerable<RedeemPost> posts) =>
        posts.OrderByDescending(p => p.Id.Length).ThenByDescending(p => p.Id, StringComparer.Ordinal).FirstOrDefault();

    private async Task<bool> ReadOfficialAsync()
    {
        var state = Load();
        var page = RedeemParser.ReadComments(await api.CommentsAsync(state.ReviewPostId, officialOnly: true, page: 1));
        return page is not null && SaveOfficial(page);
    }

    private async Task ReadPlayersAsync()
    {
        var state = Load();
        var reviewAt = state.ReviewAt ?? time.GetUtcNow();
        var votes = new RedeemVotes(reviewAt, KnownPast.Concat(state.Past));
        for (var number = 1; number <= MaxCommentPages && !votes.IsEnough; number++)
        {
            await Task.Delay(_pageGap);
            if (RedeemParser.ReadComments(await api.CommentsAsync(state.ReviewPostId, officialOnly: false, number)) is not { } page
                || SaveOfficial(page))
            {
                return;
            }

            foreach (var comment in page.Comments.Where(c => !c.IsOfficial))
            {
                votes.Add(comment);
            }

            if (!page.HasNext)
            {
                break;
            }
        }

        var codes = votes.Result();
        Log.Info(Category, $"官方还没有发，玩家评论统计到 {codes?.Codes.Count ?? 0} 个");
        if (codes is not null)
        {
            SaveCodes(codes);
        }
    }

    private bool SaveOfficial(RedeemCommentPage page)
    {
        if (RedeemParser.ReadOfficialCodes(page.Comments, Load().ReviewAt ?? time.GetUtcNow()) is not { } codes)
        {
            return false;
        }

        Log.Info(Category, $"官方发了 {codes.Codes.Count} 个");
        SaveCodes(codes);
        return true;
    }

    private void SaveCodes(RedeemCodes codes) => Update(state => state with
    {
        Codes = codes,

        // 只记官方确认过的，统计错的下次还能重新统计
        Past = codes.IsOfficial ? state.Past.Concat(codes.Codes).Distinct().TakeLast(KeepPast).ToList() : state.Past,
    });

    private static string UsedKey(CommunityAccount? account, string code) => $"{account?.RoleId}:{code}";

    private static bool IsSame(RedeemCodes? before, RedeemCodes? after) =>
        before is null || after is null
            ? before is null && after is null
            : before.Codes.SequenceEqual(after.Codes) && before.ExpiresAt == after.ExpiresAt && before.IsOfficial == after.IsOfficial;

    private void Update(Func<RedeemState, RedeemState> change)
    {
        lock (_lock)
        {
            Save(change(Load()));
        }
    }

    private RedeemState Load() => RedeemStateFormat.Read(settings.Get(SettingKeys.RedeemState));

    private void Save(RedeemState state) => settings.Set(SettingKeys.RedeemState, RedeemStateFormat.Write(state));
}
