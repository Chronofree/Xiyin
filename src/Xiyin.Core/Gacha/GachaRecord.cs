namespace Xiyin.Core.Gacha;

// 接口返回的一条记录（时间已按 UTC+8 解析）
public sealed record GachaApiItem(
    string ItemId,
    string Name,
    string ItemType,
    int Rank,
    int Count,
    DateTimeOffset Time);

// 存进数据库的一条记录
public sealed record GachaRecord(
    string PlayerId,
    string Id,
    int PoolType,
    DateTimeOffset Time,
    string ItemId,
    string Name,
    string ItemType,
    int Rank,
    int Count);

public static class GachaRecordIds
{
    // 国服服务器时间
    public static readonly TimeSpan ServerOffset = TimeSpan.FromHours(8);

    // ID = Unix 秒(10 位) + 卡池类型(2 位) + 同一秒内序号(2 位)
    public static IReadOnlyList<GachaRecord> Assign(string playerId, int poolType, IReadOnlyList<GachaApiItem> newestFirst)
    {
        var records = new List<GachaRecord>(newestFirst.Count);
        DateTimeOffset? previous = null;
        var sequence = 0;

        for (var i = newestFirst.Count - 1; i >= 0; i--)
        {
            var item = newestFirst[i];
            sequence = item.Time == previous ? sequence + 1 : 1;
            previous = item.Time;

            var id = $"{item.Time.ToUnixTimeSeconds():D10}{poolType:D2}{sequence:D2}";
            records.Add(new GachaRecord(
                playerId, id, poolType, item.Time, item.ItemId, item.Name, item.ItemType, item.Rank, item.Count));
        }

        return records;
    }

    // ID 是否符合规则：14 位数字，前缀等于时间和卡池类型，序号从 01 起
    public static bool Matches(GachaRecord record) =>
        record.Id.Length == 14
        && record.Id.All(char.IsAsciiDigit)
        && record.Id.StartsWith($"{record.Time.ToUnixTimeSeconds():D10}{record.PoolType:D2}", StringComparison.Ordinal)
        && record.Id[12..] != "00";
}