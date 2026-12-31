using System.Globalization;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Todo;

// 保存哪些待办标记过（已提醒、已完成），格式是“Key:结束时间的 Unix 秒”，用逗号分隔；过期的在下次写入时清理
internal sealed class TodoMarks(ISettingStore settings, string settingKey)
{
    // 没有截止时间的保留多久
    private static readonly TimeSpan KeepWithoutEnd = TimeSpan.FromDays(90);

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public IReadOnlyList<TodoItem> Unmarked(IEnumerable<TodoItem> items)
    {
        var marks = Read();
        return items.Where(i => !marks.Any(m => IsSame(m, i))).ToList();
    }

    public void Set(IReadOnlyList<TodoItem> items, bool marked, DateTimeOffset now)
    {
        var marks = Read().Where(m => m.Until > now.ToUnixTimeSeconds() && !items.Any(i => IsSame(m, i)));
        if (marked)
        {
            marks = marks.Concat(items.Select(i => (i.Key, (i.EndAt ?? now + KeepWithoutEnd).ToUnixTimeSeconds())));
        }

        settings.Set(settingKey, string.Join(',', marks.Select(m => string.Create(Invariant, $"{m.Key}:{m.Until}"))));
    }

    private static bool IsSame((string Key, long Until) mark, TodoItem item) =>
        mark.Key == item.Key && (item.EndAt is not { } end || mark.Until == end.ToUnixTimeSeconds());

    private List<(string Key, long Until)> Read()
    {
        var marks = new List<(string, long)>();
        foreach (var text in (settings.Get(settingKey) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var split = text.LastIndexOf(':');
            if (split > 0 && long.TryParse(text.AsSpan(split + 1), NumberStyles.None, Invariant, out var until))
            {
                marks.Add((text[..split], until));
            }
        }

        return marks;
    }
}
