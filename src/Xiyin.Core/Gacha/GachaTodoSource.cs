using Xiyin.Core.Storage;
using Xiyin.Core.Todo;

namespace Xiyin.Core.Gacha;

// 抽卡记录满 30 天没更新时提醒，之后每 30 天再提醒一次。只看抽卡页选中的账号
public sealed class GachaTodoSource(IGachaRecordStore store, IGachaSettings gachaSettings, ISettingStore settings) : ITodoSource
{
    private const int Days = 30;

    public IReadOnlyList<TodoItem> GetItems(DateTimeOffset now)
    {
        if (GachaSettings.ChoosePlayer(store.GetPlayerIds(), gachaSettings.GetSelectedPlayer()) is not { } playerId)
        {
            return [];
        }

        // 从旧版升级或只导入过文件的账号没有这个时间，从现在开始算
        var times = new GachaUpdateTimes(settings);
        if (times.Get(playerId) is not { } last)
        {
            times.Set(playerId, now);
            return [];
        }

        var days = (int)(now - last).TotalDays;
        return days < Days
            ? []
            :
            [
                new TodoItem(TodoKind.GachaRecord, $"gacha-{last.ToUnixTimeSeconds()}-{days / Days}", $"抽卡记录已 {days} 天没更新", null)
                {
                    IsSoon = true,
                    CanRemind = true,
                    Detail = "太久没更新会丢失更早的记录",
                },
            ];
    }
}
