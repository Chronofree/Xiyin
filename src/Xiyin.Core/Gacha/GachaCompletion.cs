namespace Xiyin.Core.Gacha;

public enum GachaCompletionKind
{
    Ready,

    // 表格里的记录本机都有，也不用补
    NothingNew,

    // 本机没有三星或四星的官方记录，没法补齐
    NeedOfficialRecords,

    Invalid,

    Unreadable,
}

// 一个新增或抽数有变化的五星。PullsBefore：原来的抽数，新增的为 null；Filled：在它前面补了几条
public sealed record GachaCompletionChange(GachaRecord Record, int? PullsBefore, int Pulls, int Filled);

// 导入表格前算好要写入的记录，确认后再写。Skipped：本机已有的
public sealed record GachaCompletionPlan(
    GachaCompletionKind Kind,
    string PlayerId,
    IReadOnlyList<GachaRecord> Records,
    int Skipped = 0,
    string? Error = null)
{
    // 确认时列出来，供用户核对
    public IReadOnlyList<GachaCompletionChange> Changes { get; init; } = [];

    // 可以导入，但可能填错了
    public IReadOnlyList<GachaSheetProblem> Warnings { get; init; } = [];

    // 必须改好才能导入
    public IReadOnlyList<GachaSheetProblem> Problems { get; init; } = [];

    public int Manual => Records.Count(r => r.Source == GachaRecordSource.Manual);

    public int Simulated => Records.Count(r => r.Source == GachaRecordSource.Simulated);

    public static GachaCompletionPlan Invalid(string playerId, IEnumerable<GachaSheetProblem> problems) =>
        new(GachaCompletionKind.Invalid, playerId, []) { Problems = problems.OrderBy(p => p.Line).ToList() };
}

// 把表格和已有的记录比较，找出要新增的，再按“第几抽”补齐中间的
public sealed class GachaCompletion(
    string playerId,
    GachaItems items,
    IReadOnlySet<string> standardFiveStars,
    DateTimeOffset now,
    Random random)
{
    // 国服开服
    private static readonly DateTimeOffset GameLaunch = new(2024, 5, 23, 0, 0, 0, GachaRecordIds.ServerOffset);

    private readonly List<GachaRecord> _added = [];
    private readonly List<GachaCompletionChange> _changes = [];
    private readonly List<GachaSheetProblem> _warnings = [];
    private readonly List<GachaSheetProblem> _problems = [];
    private readonly HashSet<string> _unknownNames = new(StringComparer.Ordinal);
    private readonly List<GachaSheetProblem> _missingOfficials = [];
    private int _skipped;

    // existing：这个账号已有的记录
    public GachaCompletionPlan Plan(IReadOnlyList<GachaRecord> existing, GachaSheetReadResult read)
    {
        _problems.AddRange(read.Problems);
        var pools = new List<(GachaPool Pool, GachaTimeline Timeline)>();
        foreach (var rows in read.Rows.GroupBy(r => r.Pool.Type))
        {
            var timeline = new GachaTimeline(playerId, rows.Key, existing.Where(r => r.PoolType == rows.Key));
            AddRows(timeline, rows);
            timeline.Sort();
            pools.Add((rows.First().Pool, timeline));
        }

        AddMissingOfficials(read.Rows.Count(row => row.IsOfficial));

        // 有行没读出来时先不比较前后关系，免得报出连带的问题
        if (_problems.Count > 0)
        {
            return GachaCompletionPlan.Invalid(playerId, _problems);
        }

        var needItems = false;
        foreach (var (pool, timeline) in pools)
        {
            CheckFiftyFifty(timeline, pool);
            needItems |= !Fill(timeline, pool);
        }

        if (_problems.Count > 0)
        {
            return GachaCompletionPlan.Invalid(playerId, _problems);
        }

        if (needItems)
        {
            return new GachaCompletionPlan(GachaCompletionKind.NeedOfficialRecords, playerId, []);
        }

        return new GachaCompletionPlan(
            _added.Count > 0 ? GachaCompletionKind.Ready : GachaCompletionKind.NothingNew, playerId, _added, _skipped)
        {
            Changes = _changes,
            Warnings = _warnings.OrderBy(w => w.Line).ToList(),
        };
    }

    // 官方记录一条都对不上时，多半是选错了账号，只说一次
    private void AddMissingOfficials(int officials)
    {
        if (officials > 1 && _missingOfficials.Count == officials)
        {
            _problems.Add(new GachaSheetProblem(0, "表格里的“官方”记录在当前账号里都没有，请确认表格属于当前账号。恢复备份请导入“导出…”保存的文件"));
        }
        else
        {
            _problems.AddRange(_missingOfficials);
        }
    }

    private void AddRows(GachaTimeline timeline, IEnumerable<GachaSheetRow> rows)
    {
        var lastOfDay = new Dictionary<DateTime, DateTimeOffset>();
        var seen = new Dictionary<(DateTimeOffset, string, int?), int>();
        foreach (var row in rows)
        {
            if (timeline.TakeMatch(row) is { } match)
            {
                match.Row = row;
                lastOfDay[match.Record.Time.Date] = match.Record.Time;
                _skipped++;
                if (match.Record.Rank == 5 && row.Pity < match.PityBefore)
                {
                    Problem(row, $"“{row.Name}”这一段本机已有 {match.PityBefore} 条记录，“第几抽”不能小于 {match.PityBefore}"
                        + (timeline.HasCompleted ? "。如果之前补错了，请先删除补全的记录" : ""));
                }
                else if (row.Pity > row.Pool.FiveStarPity && row.Pity > match.PityBefore)
                {
                    Problem(row, OverPity(row));
                }

                continue;
            }

            if (row.IsOfficial)
            {
                _missingOfficials.Add(new GachaSheetProblem(
                    row.Line, $"本机没有这条“官方”记录（{row.Name}）。请不要改它的时间和名称，并确认表格属于当前账号；自己加的行，来源请留空"));
                continue;
            }

            if (Check(row) is { } error)
            {
                Problem(row, error);
                continue;
            }

            var (item, reason) = Resolve(row);
            if (item is null)
            {
                Problem(row, reason);
                continue;
            }

            // 只有日期的从 0 点往后排，同一天的按表格里的顺序；每条隔 2 秒，中间留给补齐的记录
            var time = row.Precision != GachaTimePrecision.Day ? row.Time
                : lastOfDay.TryGetValue(row.Time.Date, out var last) ? last.AddSeconds(2)
                : row.Time.AddSeconds(1);
            lastOfDay[time.Date] = time;

            if (timeline.Create(time, item, GachaRecordSource.Manual) is not { } record)
            {
                Problem(row, "同一秒的记录太多");
                continue;
            }

            _added.Add(record);
            timeline.Entries.Add(new GachaTimelineEntry(record) { Row = row });
            if (time > timeline.FirstOfficial)
            {
                Warn(row, $"“{row.Name}”的时间比已有的官方记录晚，请确认日期没有写错");
            }

            if (!seen.TryAdd((row.Time, row.Name, row.Pity), row.Line))
            {
                Warn(row, $"和第 {seen[(row.Time, row.Name, row.Pity)]} 行相同，请确认没有重复填写");
            }
        }
    }

    // 只检查要新增的行
    private string? Check(GachaSheetRow row)
    {
        if (row.Time > now)
        {
            return "时间晚于现在";
        }

        if (row.Time < GameLaunch)
        {
            return $"时间早于国服开服（{GameLaunch:yyyy-MM-dd}）";
        }

        if (row.Rank == 5 && row.Pity is null)
        {
            return $"“{row.Name}”没有填写“第几抽”，不确定时请填大概的抽数";
        }

        return row.Pity > row.Pool.FiveStarPity ? OverPity(row) : null;
    }

    private static string OverPity(GachaSheetRow row) =>
        $"“{row.Name}”的第 {row.Pity} 抽超过了{row.Pool.DisplayName}的 {row.Pool.FiveStarPity} 抽保底";

    private void Problem(GachaSheetRow? row, string text) => _problems.Add(new GachaSheetProblem(row?.Line ?? 0, text));

    private void Warn(GachaSheetRow? row, string text) => _warnings.Add(new GachaSheetProblem(row?.Line ?? 0, text));

    private (GachaItem? Item, string Error) Resolve(GachaSheetRow row)
    {
        var item = items.Find(row.Name);
        if (item is not null && item.Rank != row.Rank)
        {
            return (null, $"“{row.Name}”是 {item.Rank} 星，表格里写的是 {row.Rank} 星");
        }

        if (item is null)
        {
            var type = row.ItemType is { Length: > 0 } text ? text : row.Rank == 5 ? row.Pool.FiveStarType : null;
            if (type is null || !GachaIconIndex.Supports(type))
            {
                return (null, $"请在类型里填写“{row.Name}”是角色还是武器");
            }

            item = GachaItems.NameOnly(row.Name, type, row.Rank);
            if (_unknownNames.Add(row.Name))
            {
                Warn(row, $"“{row.Name}”在本机记录里没有出现过，请确认名称没有写错");
            }
        }

        return row.Rank == 5 && row.Pool.FiveStarType is { } expected && item.ItemType != expected
            ? (null, $"{row.Pool.DisplayName}的五星只能是{expected}")
            : (item, "");
    }

    // 歪了以后下一个五星必为 UP
    private void CheckFiftyFifty(GachaTimeline timeline, GachaPool pool)
    {
        if (!pool.FiftyFifty)
        {
            return;
        }

        GachaTimelineEntry? previous = null;
        foreach (var entry in timeline.Entries.Where(e => e.Record.Rank == 5))
        {
            if (previous is not null
                && (previous.IsNew || entry.IsNew)
                && standardFiveStars.Contains(previous.Record.ItemId)
                && standardFiveStars.Contains(entry.Record.ItemId))
            {
                Problem(
                    entry.IsNew ? entry.Row : previous.Row,
                    $"“{previous.Record.Name}”和“{entry.Record.Name}”连续两次歪了，中间应该还有一个 UP 五星，请补上或检查顺序");
            }

            previous = entry;
        }
    }

    // 每一段从上一个五星之后到下一个五星为止；差多少抽就在这一段最前面补多少。没有物品可选时返回 false
    private bool Fill(GachaTimeline timeline, GachaPool pool)
    {
        var entries = timeline.Entries;
        var start = 0;
        while (start < entries.Count)
        {
            var five = entries.FindIndex(start, e => e.Record.Rank == 5);
            var end = five < 0 ? entries.Count - 1 : five;

            var missing = 0;
            GachaSheetRow? reason = null;
            for (var i = start; i <= end; i++)
            {
                if (entries[i].Row is { Pity: { } pity } row && pity - (i - start + 1) > missing)
                {
                    missing = pity - (i - start + 1);
                    reason = row;
                }
            }

            var pulls = end - start + 1 + missing;
            var last = entries[end];
            if (last is { IsNew: true, Record.Rank: 5 } && last.Row?.Pity < pulls)
            {
                Problem(last.Row, $"“{last.Record.Name}”和上一个五星之间已有 {pulls - 1} 条记录，“第几抽”至少是 {pulls}，请检查时间和抽数");
            }
            else if (missing > 0)
            {
                if (pulls > pool.FiveStarPity)
                {
                    Problem(reason, $"按“第几抽”补齐后是 {pulls} 抽，超过了{pool.DisplayName}的 {pool.FiveStarPity} 抽保底");
                }
                else if (items.ThreeStars.Count == 0 || items.FourStars.Count == 0)
                {
                    return false;
                }
                else if (timeline.Fill(start, end, missing, items, random) is { } filled)
                {
                    _added.AddRange(filled);
                }
                else
                {
                    Problem(reason, "和上一个五星的时间太近，补不进中间的记录");
                }
            }

            if (last.Record.Rank == 5 && last.PityBefore != pulls)
            {
                _changes.Add(new GachaCompletionChange(last.Record, last.PityBefore, pulls, missing));
                if (pulls < last.PityBefore)
                {
                    Warn(last.Row, $"“{last.Record.Name}”会从第 {last.PityBefore} 抽变成第 {pulls} 抽，请确认前面新增的五星时间没有写错");
                }
            }

            start = end + 1;
        }

        return true;
    }
}
