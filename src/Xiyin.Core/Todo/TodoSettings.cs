using Xiyin.Core.Storage;

namespace Xiyin.Core.Todo;

public interface ITodoSettings
{
    // 关闭后不弹提示，也不算快到期，列表里照常显示
    bool GetRemind(TodoKind kind);

    void SetRemind(TodoKind kind, bool remind);
}

public sealed class TodoSettings(ISettingStore settings) : ITodoSettings
{
    public bool GetRemind(TodoKind kind) => !ReadMuted().Contains(kind.ToString());

    public void SetRemind(TodoKind kind, bool remind)
    {
        var muted = ReadMuted();
        muted.Remove(kind.ToString());
        if (!remind)
        {
            muted.Add(kind.ToString());
        }

        settings.Set(SettingKeys.TodoMuted, string.Join(',', muted));
    }

    private List<string> ReadMuted() =>
        (settings.Get(SettingKeys.TodoMuted) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
}
