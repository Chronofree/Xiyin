namespace Xiyin.Core.Resource;

// 下载服务器按清单顺序使用，当前的出错就换下一个，所有下载共用
public sealed class CdnPool
{
    private readonly IReadOnlyList<string> _urls;
    private int _index;

    public CdnPool(IReadOnlyList<string> urls)
    {
        if (urls.Count == 0)
        {
            throw new ArgumentException("至少需要一个下载服务器", nameof(urls));
        }

        _urls = urls;
    }

    public IReadOnlyList<string> All => _urls;

    public string Current => _urls[Volatile.Read(ref _index) % _urls.Count];

    // 只有出错的仍是当前服务器时才切换，避免几个下载同时出错时连跳几个
    public void ReportFailure(string url)
    {
        var index = Volatile.Read(ref _index);
        if (_urls[index % _urls.Count] == url)
        {
            Interlocked.CompareExchange(ref _index, index + 1, index);
        }
    }
}
