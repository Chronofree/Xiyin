using System.Text;
using System.Text.Json;

namespace Xiyin.Core.Resource;

// 更新进度记录，存在临时目录里；中断后继续时跳过已完成的步骤
public sealed class UpdateJournal
{
    public const string FileName = "progress.json";

    private const string PredownloadPrefix = "predownload/";
    private const string ModePrefix = "mode/";
    private const string VerifiedPrefix = "verified/";
    private const string FallbackPrefix = "fallback/";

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
                                        && !key.StartsWith(ModePrefix, StringComparison.Ordinal)
                                        && !key.StartsWith(VerifiedPrefix, StringComparison.Ordinal)
                                        && !key.StartsWith(FallbackPrefix, StringComparison.Ordinal));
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
    public static UpdateJournal Load(string staging, string from) => Read(staging, from);

    // 已经开始替换游戏文件，不管是从哪个版本开始的
    public static bool IsReplacing(string staging) => Read(staging, null).HasReplaced;

    private static UpdateJournal Read(string staging, string? from)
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
                    && (from is null || value.GetString() == from)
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

        return new UpdateJournal(path, from ?? "", done);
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

    public void MarkDone(string key) => MarkDone([key]);

    // 一次记多个，只写一次文件
    public void MarkDone(IEnumerable<string> keys)
    {
        lock (_lock)
        {
            var added = false;
            foreach (var key in keys)
            {
                added |= _done.Add(key);
            }

            if (added)
            {
                SaveLocked();
            }
        }
    }

    // ===== 记录的步骤 =====

    // 这一组已合成并放进游戏目录
    public static string GroupKey(string pack, string diff) => $"{pack}/group/{diff}";

    // 整个替换的文件已放好
    public static string FilesKey(string pack) => pack + "/files";

    // 新版本不用的文件已删除
    public static string DeleteKey(string pack) => pack + "/delete";

    // 没有补丁的包已按清单核对完
    public static string FullKey(string pack) => pack + "/full";

    public static string PredownloadKey(string pack) => PredownloadPrefix + pack;

    // 这一组合成失败过，继续时直接下载
    public static string FallbackKey(string pack, string diff) => $"{FallbackPrefix}{pack}/{diff}";

    // 下载好并核对过的补丁文件；校验值变了就对不上，需要重新核对
    public static string VerifiedKey(string pack, ResourceFile file) => $"{VerifiedPrefix}{pack}/{file.Dest}/{file.Md5}";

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
