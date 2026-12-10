using System.Text.Json;

namespace Xiyin.Core.Community;

public sealed record DailyItem(string Name, int Current, int Total, DateTimeOffset? ResetAt);

public sealed record DailyData(
    DateTimeOffset ServerTime,
    DailyItem? Energy,
    DailyItem? StoreEnergy,
    DailyItem? Liveness,
    int? BattlePassLevel,
    DailyItem? BattlePassWeek,
    DailyItem? Weekly,
    DailyItem? WeeklyRouge,
    DailyItem? WeeklyFrame,
    DailyItem? Tower,
    DailyItem? NewTower,
    DailyItem? SlashTower);

public sealed record BoxCount(string Name, int Count);

public sealed record BaseData(
    int Level,
    int WorldLevel,
    int ActiveDays,
    int AchievementCount,
    IReadOnlyList<BoxCount> TreasureBoxes,
    IReadOnlyList<BoxCount> PhantomBoxes);

public static class GameDataParser
{
    public static DailyData? ReadDaily(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Long(root, "serverTime") is not { } serverTime)
            {
                return null;
            }

            int? passLevel = null;
            DailyItem? passWeek = null;
            if (root.TryGetProperty("battlePassData", out var pass) && pass.ValueKind == JsonValueKind.Array)
            {
                var items = pass.EnumerateArray().Select(Item).ToList();
                passLevel = items.ElementAtOrDefault(0)?.Current;
                passWeek = items.ElementAtOrDefault(1);
            }

            return new DailyData(
                DateTimeOffset.FromUnixTimeSeconds(serverTime),
                Item(root, "energyData"),
                Item(root, "storeEnergyData"),
                Item(root, "livenessData"),
                passLevel,
                passWeek,
                Item(root, "weeklyData"),
                Item(root, "weeklyRougeData"),
                Item(root, "weeklyFrameData"),
                Item(root, "towerData"),
                Item(root, "newTowerData"),
                Item(root, "slashTowerData"));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    public static BaseData? ReadBase(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            return new BaseData(
                Int(root, "level") ?? 0,
                Int(root, "worldLevel") ?? 0,
                Int(root, "activeDays") ?? 0,
                Int(root, "achievementCount") ?? 0,
                Boxes(root, "treasureBoxList"),
                Boxes(root, "phantomBoxList"));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static DailyItem? Item(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var element) ? Item(element) : null;

    private static DailyItem? Item(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        DateTimeOffset? reset = Long(element, "refreshTimeStamp") is { } seconds && seconds > 0
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
        return new DailyItem(
            element.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "",
            Int(element, "cur") ?? 0,
            Int(element, "total") ?? 0,
            reset);
    }

    private static IReadOnlyList<BoxCount> Boxes(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<BoxCount>();
        }

        return list.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.Object)
            .Select(e => new BoxCount(
                e.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "",
                Int(e, "num") ?? 0))
            .ToList();
    }

    private static int? Int(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : null;

    private static long? Long(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)
            ? number
            : null;
}

public static class StaminaEstimate
{
    public static readonly TimeSpan PointInterval = TimeSpan.FromMinutes(6);

    // 按回满时间倒推当前体力
    public static int Current(DailyItem energy, DateTimeOffset now)
    {
        if (energy.ResetAt is not { } full)
        {
            return energy.Current;
        }

        if (now >= full)
        {
            return energy.Total;
        }

        var missing = (int)Math.Ceiling((full - now) / PointInterval);
        return Math.Clamp(energy.Total - missing, energy.Current, energy.Total);
    }
}
