using Xiyin.Core.Storage;

namespace Xiyin.Core.Community;

public interface IBriefingService
{
    // 从新到旧
    IReadOnlyList<BriefingRecord> GetRecords(CommunityAccount account, BriefingKind kind);

    // 距上次读取超过 10 分钟
    bool NeedsRefresh(CommunityAccount account, DateTimeOffset now);

    // 读期数列表，再读需要的期数并保存；同一角色同时只读一次
    Task<CommunityResult<bool>> RefreshAsync(CommunityAccount account, CancellationToken cancellationToken = default);

    // 后台每天一次：为每个没失效的角色读一次；今天已读完时返回 false
    Task<bool> RunDailyAsync(CancellationToken cancellationToken = default);
}

public sealed class BriefingService : IBriefingService
{
    public static readonly TimeSpan Gap = AccountDataReader.Gap;

    private readonly ICommunityApi _api;
    private readonly AccessTokenProvider _tokens;
    private readonly IBriefingRecordStore _records;
    private readonly TimeProvider _time;
    private readonly AccountDataReader _reader;

    public BriefingService(
        ICommunityAccountStore accounts,
        ICommunityApi api,
        AccessTokenProvider tokens,
        AccessTokenCache tokenCache,
        IBriefingRecordStore records,
        ISettingStore settings,
        TimeProvider time,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _api = api;
        _tokens = tokens;
        _records = records;
        _time = time;
        _reader = new AccountDataReader(
            accounts,
            tokenCache,
            settings,
            time,
            delay ?? ((span, token) => Task.Delay(span, time, token)),
            SettingKeys.CommunityBriefingLastDone,
            ReadAsync);
    }

    public IReadOnlyList<BriefingRecord> GetRecords(CommunityAccount account, BriefingKind kind) =>
        _records.GetAll(account.UserId, account.RoleId, kind);

    public bool NeedsRefresh(CommunityAccount account, DateTimeOffset now) =>
        AccountDataReader.NeedsRefresh(_records.GetLastFetched(account.UserId, account.RoleId), now);

    public Task<CommunityResult<bool>> RefreshAsync(CommunityAccount account, CancellationToken cancellationToken = default) =>
        _reader.RefreshAsync(account, cancellationToken);

    public Task<bool> RunDailyAsync(CancellationToken cancellationToken = default) => _reader.RunDailyAsync(cancellationToken);

    // 最新一期每次都读；上一期读到最终结果为止；更早的只在本机没有时读一次
    public static bool ShouldFetch(int position, BriefingRecord? saved) =>
        position == 0 || saved is not { Final: true };

    // 第一次看到某期不是最新一期时记下时间；更早的期数早已结束
    public static DateTimeOffset? ClosedAt(int position, BriefingRecord? saved, DateTimeOffset now) =>
        position == 0 ? null
        : saved?.ClosedAt ?? (position == 1 ? now : DateTimeOffset.UnixEpoch);

    private async Task<CommunityResult<bool>> ReadAsync(CommunityCredential credential, CommunityRole role, CancellationToken cancellationToken)
    {
        var list = await _api.GetBriefingPeriodsAsync(credential, cancellationToken);
        if (!list.IsSuccess || list.Value is not { } listJson)
        {
            return list.FailAs<bool>();
        }

        if (BriefingParser.ReadPeriods(listJson) is not { } periods)
        {
            return CommunityResult<bool>.Fail(CommunityApiStatus.InvalidResponse);
        }

        CommunityResult<bool>? firstFailure = null;
        foreach (var kind in BriefingKinds.All)
        {
            var listed = periods[kind];
            for (var position = 0; position < listed.Count; position++)
            {
                var period = listed[position];
                var saved = _records.Get(role.UserId, role.RoleId, kind, period.Index);
                if (!ShouldFetch(position, saved))
                {
                    continue;
                }

                var read = await _tokens.WithTokenAsync(
                    credential, role, token => _api.GetBriefingAsync(credential, role, token, kind, period.Index, cancellationToken), cancellationToken);
                if (read.Status == CommunityApiStatus.LoginExpired)
                {
                    return read.FailAs<bool>();
                }

                if (!read.IsSuccess || read.Value is not { } json || BriefingParser.Read(json) is null)
                {
                    firstFailure ??= read.IsSuccess
                        ? CommunityResult<bool>.Fail(CommunityApiStatus.InvalidResponse)
                        : read.FailAs<bool>();
                    continue;
                }

                var now = _time.GetUtcNow();
                _records.Save(role, new BriefingRecord(kind, period.Index, period.Title, now, ClosedAt(position, saved, now), json));
            }
        }

        return firstFailure ?? CommunityResult<bool>.Ok(true);
    }
}
