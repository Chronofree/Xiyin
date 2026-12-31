using System.Globalization;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Gacha;

// 每个 UID 上次更新成功的时间，存成“UID:Unix 秒”，用逗号分隔
internal sealed class GachaUpdateTimes(ISettingStore settings)
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public DateTimeOffset? Get(string playerId) =>
        Read().TryGetValue(playerId, out var seconds) ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

    public void Set(string playerId, DateTimeOffset time)
    {
        var times = Read();
        times[playerId] = time.ToUnixTimeSeconds();
        Write(times);
    }

    public void Remove(string playerId)
    {
        var times = Read();
        if (times.Remove(playerId))
        {
            Write(times);
        }
    }

    private Dictionary<string, long> Read()
    {
        var times = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var text in (settings.Get(SettingKeys.GachaLastUpdate) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (text.Split(':') is [var playerId, var value]
                && long.TryParse(value, NumberStyles.None, Invariant, out var seconds)
                && seconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds())
            {
                times[playerId] = seconds;
            }
        }

        return times;
    }

    private void Write(Dictionary<string, long> times) =>
        settings.Set(SettingKeys.GachaLastUpdate, string.Join(',', times.Select(t => string.Create(Invariant, $"{t.Key}:{t.Value}"))));
}
