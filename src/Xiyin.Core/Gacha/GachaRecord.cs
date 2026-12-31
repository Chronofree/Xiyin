using System.Globalization;

namespace Xiyin.Core.Gacha;

// 接口返回的一条记录（时间已按 UTC+8 解析）
public sealed record GachaApiItem(
    string ItemId,
    string Name,
    string ItemType,
    int Rank,
    int Count,
    DateTimeOffset Time);

public enum GachaRecordSource
{
    // 游戏接口返回的
    Official = 0,

    // 用户在表格里补的
    Manual = 1,

    // 按抽数自动补齐的
    Simulated = 2,
}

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
    int Count,
    GachaRecordSource Source = GachaRecordSource.Official);

public static class GachaRecordIds
{
    // 国服服务器时间
    public static readonly TimeSpan ServerOffset = TimeSpan.FromHours(8);

    public const int MaxSequence = 99;

    // 补全的记录 ID 末尾多一个字母，不会和官方记录相同
    private const char CompletedSuffix = 'm';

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

            var id = Format(item.Time, poolType, sequence);
            records.Add(new GachaRecord(
                playerId, id, poolType, item.Time, item.ItemId, item.Name, item.ItemType, item.Rank, item.Count));
        }

        return records;
    }

    public static string ForCompleted(DateTimeOffset time, int poolType, int sequence) =>
        Format(time, poolType, sequence) + CompletedSuffix;

    // 同一秒内的序号
    public static int SequenceOf(GachaRecord record) => int.Parse(record.Id.AsSpan(12, 2), CultureInfo.InvariantCulture);

    // ID 是否符合规则：14 位数字，前缀等于时间和卡池类型，序号从 01 起；补全的记录末尾多一个字母
    public static bool Matches(GachaRecord record)
    {
        var id = record.Id;
        if (record.Source != GachaRecordSource.Official)
        {
            if (!id.EndsWith(CompletedSuffix))
            {
                return false;
            }

            id = id[..^1];
        }

        return id.Length == 14
            && id.All(char.IsAsciiDigit)
            && id.StartsWith($"{record.Time.ToUnixTimeSeconds():D10}{record.PoolType:D2}", StringComparison.Ordinal)
            && id[12..] != "00";
    }

    private static string Format(DateTimeOffset time, int poolType, int sequence) =>
        $"{time.ToUnixTimeSeconds():D10}{poolType:D2}{sequence:D2}";
}