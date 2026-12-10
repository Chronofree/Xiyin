using System.Globalization;
using System.Text.Json;

namespace Xiyin.Core.Community;

public enum TowerKind
{
    // 逆境深塔
    Adversity,

    // 终焉矩阵
    Matrix,

    // 冥歌海墟
    Slash,
}

public static class TowerKinds
{
    public static readonly IReadOnlyList<TowerKind> All = new[] { TowerKind.Adversity, TowerKind.Matrix, TowerKind.Slash };

    // 存进数据库的名字
    public static string Key(TowerKind kind) => kind switch
    {
        TowerKind.Adversity => "adversity",
        TowerKind.Matrix => "matrix",
        _ => "slash",
    };

    public static TowerKind? FromKey(string key) => key switch
    {
        "adversity" => TowerKind.Adversity,
        "matrix" => TowerKind.Matrix,
        "slash" => TowerKind.Slash,
        _ => null,
    };

    public static string Name(TowerKind kind) => kind switch
    {
        TowerKind.Adversity => "逆境深塔",
        TowerKind.Matrix => "终焉矩阵",
        _ => "冥歌海墟",
    };
}

public sealed record TowerRole(int RoleId, string IconUrl);

public sealed record TowerBuff(int Id, string Name, string IconUrl, string Description);

// ===== 逆境深塔 =====

public sealed record AdversityFloor(int Floor, int Star, IReadOnlyList<TowerRole> Roles);

public sealed record AdversityArea(int Id, string Name, int Star, int MaxStar, IReadOnlyList<AdversityFloor> Floors);

public sealed record AdversityDifficulty(int Id, string Name, IReadOnlyList<AdversityArea> Areas)
{
    public int Star => Areas.Sum(a => a.Star);

    public int MaxStar => Areas.Sum(a => a.MaxStar);
}

// 难度：深境区（3）在最前，其余从高到低
public sealed record AdversityData(bool Unlocked, IReadOnlyList<AdversityDifficulty> Difficulties);

// ===== 终焉矩阵 =====

public sealed record MatrixTeam(int Round, int Score, int PassBoss, int BossCount, IReadOnlyList<TowerRole> Roles, IReadOnlyList<TowerBuff> Buffs);

// Id：0 稳态协议，1 奇点扩张
public sealed record MatrixMode(int Id, bool HasRecord, int Score, int Rank, int PassBoss, int BossCount, int Round, IReadOnlyList<MatrixTeam> Teams)
{
    public string Name => Id == 0 ? "稳态协议" : "奇点扩张";
}

public sealed record MatrixData(
    bool Unlocked,
    int CycleId,
    int Reward,
    int TotalReward,
    DateTimeOffset? SeasonBegin,
    DateTimeOffset? SeasonEnd,
    IReadOnlyList<MatrixMode> Modes);

// ===== 冥歌海墟 =====

public sealed record SlashHalf(int Score, string BuffName, string BuffIconUrl, string BuffDescription, int BuffQuality, IReadOnlyList<TowerRole> Roles);

public sealed record SlashChallenge(int Id, string Name, string Rank, int Score, IReadOnlyList<SlashHalf> Halves);

public sealed record SlashDifficulty(int Id, string Name, int Score, int MaxScore, string TeamIconUrl, IReadOnlyList<SlashChallenge> Challenges);

public sealed record SlashData(bool Unlocked, IReadOnlyList<SlashDifficulty> Difficulties);

// 保存时用：剩余时间（毫秒，已结束为负）和有没有记录
public sealed record TowerPeriodInfo(bool Unlocked, long? RemainingMs, bool HasRecord);

public static class TowerPeriods
{
    private const long HourMs = 3_600_000;

    // 这一期的结束时间 = 取到的时间 + 剩余时间，取整到小时
    public static DateTimeOffset EndOf(DateTimeOffset fetchedAt, long remainingMs)
    {
        var end = fetchedAt.ToUnixTimeMilliseconds() + remainingMs;
        return DateTimeOffset.FromUnixTimeMilliseconds((end + HourMs / 2) / HourMs * HourMs);
    }
}

public static class TowerParser
{
    // JSON 不对时返回 null
    public static TowerPeriodInfo? ReadPeriod(TowerKind kind, string json) => kind switch
    {
        TowerKind.Adversity => ReadAdversity(json) is { } a
            ? new TowerPeriodInfo(a.Unlocked, Remaining(json, "seasonEndTime"), a.Difficulties.Any(d => d.Star > 0))
            : null,
        TowerKind.Matrix => ReadMatrix(json) is { } m
            ? new TowerPeriodInfo(m.Unlocked, Remaining(json, "endTime"), m.Modes.Any(x => x.HasRecord))
            : null,
        _ => ReadSlash(json) is { } s
            ? new TowerPeriodInfo(s.Unlocked, Remaining(json, "seasonEndTime"), s.Difficulties.Any(d => d.Challenges.Any(c => c.Score > 0)))
            : null,
    };

    public static AdversityData? ReadAdversity(string json) => Read(json, root =>
    {
        var difficulties = new List<AdversityDifficulty>();
        foreach (var d in Items(root, "difficultyList"))
        {
            var areas = new List<AdversityArea>();
            foreach (var a in Items(d, "towerAreaList"))
            {
                var floors = Items(a, "floorList")
                    .Select(f => new AdversityFloor(Int(f, "floor"), Int(f, "star"), Roles(f, "roleList")))
                    .OrderBy(f => f.Floor)
                    .ToList();
                areas.Add(new AdversityArea(Int(a, "areaId"), Text(a, "areaName"), Int(a, "star"), Int(a, "maxStar"), floors));
            }

            difficulties.Add(new AdversityDifficulty(Int(d, "difficulty"), Text(d, "difficultyName"), areas.OrderBy(a => a.Id).ToList()));
        }

        var ordered = difficulties
            .OrderBy(d => d.Id == 3 ? 0 : 1)
            .ThenByDescending(d => d.Id)
            .ToList();
        return new AdversityData(Bool(root, "isUnlock"), ordered);
    });

    public static MatrixData? ReadMatrix(string json) => Read(json, root =>
    {
        var modes = new List<MatrixMode>();
        foreach (var m in Items(root, "modeDetails"))
        {
            var teams = Items(m, "teams")
                .Select(t => new MatrixTeam(
                    Int(t, "round"),
                    Int(t, "score"),
                    Int(t, "passBoss"),
                    Int(t, "bossCount"),
                    Roles(t, "roleList"),
                    Items(t, "buffs")
                        .Select(b => new TowerBuff(Int(b, "buffId"), Text(b, "buffName"), Text(b, "buffIcon"), Text(b, "desc")))
                        .ToList()))
                .ToList();
            modes.Add(new MatrixMode(
                Int(m, "modeId"),
                Bool(m, "hasRecord"),
                Int(m, "score"),
                Int(m, "rank"),
                Int(m, "passBoss"),
                Int(m, "bossCount"),
                Int(m, "round"),
                teams));
        }

        return new MatrixData(
            Bool(root, "isUnlock"),
            Int(root, "cycleId"),
            Int(root, "reward"),
            Int(root, "totalReward"),
            Time(root, "seasonBeginTime"),
            Time(root, "seasonEndTime"),
            modes.OrderBy(m => m.Id).ToList());
    });

    public static SlashData? ReadSlash(string json) => Read(json, root =>
    {
        var difficulties = new List<SlashDifficulty>();
        foreach (var d in Items(root, "difficultyList"))
        {
            var challenges = Items(d, "challengeList")
                .Select(c => new SlashChallenge(
                    Int(c, "challengeId"),
                    Text(c, "challengeName"),
                    Text(c, "rank"),
                    Int(c, "score"),
                    Items(c, "halfList")
                        .Select(h => new SlashHalf(
                            Int(h, "score"),
                            Text(h, "buffName"),
                            Text(h, "buffIcon"),
                            Text(h, "buffDescription"),
                            Int(h, "buffQuality"),
                            Roles(h, "roleList")))
                        .ToList()))
                .OrderBy(c => c.Id)
                .ToList();
            difficulties.Add(new SlashDifficulty(
                Int(d, "difficulty"),
                Text(d, "difficultyName"),
                Int(d, "allScore"),
                Int(d, "maxScore"),
                Text(d, "teamIcon"),
                challenges));
        }

        return new SlashData(Bool(root, "isUnlock"), difficulties.OrderBy(d => d.Id).ToList());
    });

    private static T? Read<T>(string json, Func<JsonElement, T> read)
        where T : class
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object ? read(document.RootElement) : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static long? Remaining(string json, string name)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return Long(document.RootElement, name);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static IEnumerable<JsonElement> Items(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var list)
        && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).ToList()
            : Enumerable.Empty<JsonElement>();

    private static IReadOnlyList<TowerRole> Roles(JsonElement element, string name) =>
        Items(element, name).Select(r => new TowerRole(Int(r, "roleId"), Text(r, "iconUrl"))).ToList();

    private static int Int(JsonElement element, string name) =>
        Long(element, name) is { } value && value >= int.MinValue && value <= int.MaxValue ? (int)value : 0;

    private static long? Long(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetInt64(out var number) => number,
            JsonValueKind.String when long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) => number,
            _ => null,
        };
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    private static bool Bool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static DateTimeOffset? Time(JsonElement element, string name) =>
        Long(element, name) is { } ms && ms > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
}
