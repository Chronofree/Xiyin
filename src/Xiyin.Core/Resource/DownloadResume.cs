namespace Xiyin.Core.Resource;

// 一次下载里已经计入进度的文件和分块：续传核对、失败重试时不重复计数，也不重复核对
public sealed class DownloadResume
{
    private readonly object _lock = new();
    private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _inspected = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _partials = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<int>> _chunks = new(StringComparer.OrdinalIgnoreCase);

    // 完整的文件第一次计入时返回 true
    public bool TryCountFile(string path)
    {
        lock (_lock)
        {
            return _files.Add(path);
        }
    }

    // 未完成的文件第一次核对时返回 true，之后不再核对
    public bool BeginInspect(string path)
    {
        lock (_lock)
        {
            return _inspected.Add(path);
        }
    }

    // 上次暂停时没下完的那一块已计入进度
    public void CountPartial(string path)
    {
        lock (_lock)
        {
            _partials.Add(path);
        }
    }

    public bool IsPartialCounted(string path)
    {
        lock (_lock)
        {
            return _partials.Contains(path);
        }
    }

    public bool IsChunkCounted(string path, int index)
    {
        lock (_lock)
        {
            return _chunks.TryGetValue(path, out var set) && set.Contains(index);
        }
    }

    // 分块第一次计入时返回 true
    public bool TryCountChunk(string path, int index)
    {
        lock (_lock)
        {
            if (!_chunks.TryGetValue(path, out var set))
            {
                set = [];
                _chunks[path] = set;
            }

            return set.Add(index);
        }
    }
}
