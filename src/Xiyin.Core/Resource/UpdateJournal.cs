using System.Text;
using System.Text.Json;

namespace Xiyin.Core.Resource;

// 更新进度记录，存在临时目录里；中断后继续时跳过已完成的步骤
public sealed class UpdateJournal
{
    public const string FileName = "progress.json";

    private const string PredownloadPrefix = "predownload/";
    private const string ModePrefix = "mode/";

    private readonly string _path;
    private readonly HashSet<string> _done;
    private readonly object _lock = new();

    private UpdateJournal(string path, string from, HashSet<string> done)
    {
        _path = path;
        From = from;
        _done = done;
    }

    public string From { get; }

    // 已经有文件放进游戏目录（中断后游戏目录新旧混在一起）
    public bool HasReplaced
    {
        get
        {
            lock (_lock)
            {
                return _done.Any(key => !key.StartsWith(PredownloadPrefix, StringComparison.Ordinal)
                                        && !key.StartsWith(ModePrefix, StringComparison.Ordinal));
            }
        }
    }

    // 预下载过（补丁已在临时目录）
    public bool HasPredownloaded
    {
        get
        {
            lock (_lock)
            {
                return _done.Any(key => key.StartsWith(PredownloadPrefix, StringComparison.Ordinal));
            }
        }
    }

    // 从哪个版本开始的记录对不上时，当作没有记录
    public static UpdateJournal Load(string staging, string from)
    {
        var path = Path.Combine(staging, FileName);
        var done = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            if (File.Exists(path))
            {
                using var document = JsonDocument.Parse(File.ReadAllText(path));
                var root = document.RootElement;
                if (root.TryGetProperty("from", out var value)
                    && value.ValueKind == JsonValueKind.String
                    && value.GetString() == from
                    && root.TryGetProperty("done", out var list)
                    && list.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in list.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String && item.GetString() is { } key)
                        {
                            done.Add(key);
                        }
                    }
                }
            }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            done.Clear();
        }

        return new UpdateJournal(path, from, done);
    }

    // 这个版本用的下载模式；没记过时为 null
    public ResourceMode? Mode
    {
        get
        {
            lock (_lock)
            {
                return _done.Contains(ModePrefix + nameof(ResourceMode.Minimal)) ? ResourceMode.Minimal
                    : _done.Contains(ModePrefix + nameof(ResourceMode.Full)) ? ResourceMode.Full
                    : null;
            }
        }
    }

    public void SetMode(ResourceMode mode)
    {
        lock (_lock)
        {
            _done.RemoveWhere(key => key.StartsWith(ModePrefix, StringComparison.Ordinal));
            _done.Add(ModePrefix + mode);
            SaveLocked();
        }
    }

    public bool IsDone(string key)
    {
        lock (_lock)
        {
            return _done.Contains(key);
        }
    }

    public void MarkDone(string key)
    {
        lock (_lock)
        {
            if (_done.Add(key))
            {
                SaveLocked();
            }
        }
    }

    private void SaveLocked()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("from", From);
            writer.WriteStartArray("done");
            foreach (var item in _done.Order(StringComparer.Ordinal))
            {
                writer.WriteStringValue(item);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        var temp = _path + ".tmp";
        File.WriteAllText(temp, Encoding.UTF8.GetString(stream.ToArray()));
        File.Move(temp, _path, overwrite: true);
    }
}
