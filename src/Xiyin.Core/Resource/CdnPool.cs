using Xiyin.Core.Logging;

namespace Xiyin.Core.Resource;

// 一个下载节点的速度，字节 / 秒；连不上时为 0
public sealed record CdnSpeed(string Url, double BytesPerSecond);

// 下载节点，所有下载共用：测过速就先用最快的；当前的出错，或明显比别的节点慢，就换一个
public sealed class CdnPool
{
    // 每隔这么久看一次当前节点的速度
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(20);

    // 这么久没有数据，说明中间在做别的事（合成、核对），重新开始计
    private static readonly TimeSpan IdleGap = TimeSpan.FromSeconds(5);

    // 不到其他节点的一半算慢
    private const double SlowRatio = 0.5;

    private readonly TimeProvider _time;
    private readonly object _lock = new();
    private readonly Dictionary<string, double> _speeds = [];

    // 因为太慢换掉的节点
    private readonly HashSet<string> _slow = [];

    private IReadOnlyList<string> _urls;
    private int _index;
    private bool _ranked;
    private DateTimeOffset _windowStart;
    private DateTimeOffset _lastBytes = DateTimeOffset.MinValue;
    private long _windowBytes;

    public CdnPool(IReadOnlyList<string> urls, TimeProvider? time = null)
    {
        if (urls.Count == 0)
        {
            throw new ArgumentException("至少需要一个下载节点", nameof(urls));
        }

        _urls = urls;
        _time = time ?? TimeProvider.System;
    }

    public IReadOnlyList<string> All
    {
        get
        {
            lock (_lock)
            {
                return _urls;
            }
        }
    }

    public string Current
    {
        get
        {
            lock (_lock)
            {
                return _urls[_index];
            }
        }
    }

    // 有多个节点、还没测过速
    public bool NeedsRanking
    {
        get
        {
            lock (_lock)
            {
                return !_ranked && _urls.Count > 1;
            }
        }
    }

    // 按测速结果从快到慢排，用最快的；一样快的保持清单里的顺序
    public void Rank(IReadOnlyList<CdnSpeed> speeds)
    {
        lock (_lock)
        {
            _ranked = true;
            foreach (var (url, speed) in speeds)
            {
                _speeds[url] = speed;
            }

            _urls = _urls.OrderByDescending(SpeedOf).ToList();
            SwitchTo(0);
            Log.Info("资源", $"下载节点测速：{string.Join("、", _urls.Select(u => $"{HostOf(u)} {SpeedText(SpeedOf(u))}"))}");
        }
    }

    // 只有出错的仍是当前节点时才换，避免几个下载同时出错时连跳几个
    public void ReportFailure(string url)
    {
        lock (_lock)
        {
            if (_urls[_index] != url || _urls.Count == 1)
            {
                return;
            }

            _speeds[url] = 0;
            SwitchTo((_index + 1) % _urls.Count);
            Log.Warning("资源", $"下载节点 {HostOf(url)} 出错，换到 {HostOf(_urls[_index])}");
        }
    }

    // 从 url 收到 bytes 个字节；返回 true 表示这个节点已经因为太慢被换掉，剩下的部分改从当前节点下载
    public bool ReportBytes(string url, int bytes)
    {
        lock (_lock)
        {
            if (_urls[_index] != url)
            {
                return _slow.Contains(url);
            }

            var now = _time.GetUtcNow();
            var idle = now - _lastBytes > IdleGap;
            _lastBytes = now;
            if (idle)
            {
                ResetWindow(now);
                return false;
            }

            _windowBytes += bytes;
            var elapsed = now - _windowStart;
            if (elapsed < Window)
            {
                return false;
            }

            var speed = _windowBytes / elapsed.TotalSeconds;
            ResetWindow(now);
            return _ranked && LeaveIfSlow(url, speed);
        }
    }

    // 换掉的节点记下实际速度，所以大家都慢时每个最多试一次，不会来回换
    private bool LeaveIfSlow(string url, double speed)
    {
        _speeds[url] = speed;
        var best = _urls.Where(u => u != url).MaxBy(SpeedOf);
        if (best is null || speed >= SpeedOf(best) * SlowRatio)
        {
            return false;
        }

        _slow.Add(url);
        SwitchTo(_urls.ToList().IndexOf(best));
        Log.Info("资源", $"下载节点 {HostOf(url)} 只有 {SpeedText(speed)}，换到 {HostOf(best)}（{SpeedText(SpeedOf(best))}）");
        return true;
    }

    private void SwitchTo(int index)
    {
        _index = index;
        _slow.Remove(_urls[index]);
        ResetWindow(_time.GetUtcNow());
    }

    private void ResetWindow(DateTimeOffset now)
    {
        _windowStart = now;
        _windowBytes = 0;
    }

    private double SpeedOf(string url) => _speeds.GetValueOrDefault(url);

    private static string SpeedText(double speed) => speed > 0 ? ResourceText.Speed(speed) : "连不上";

    private static string HostOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : url;
}
