using Xiyin.Core.Community;
using Xiyin.Core.Logging;

namespace Xiyin.Core.Activity;

public interface IActivityService
{
    // 上次获取的内容，没有时为 null
    ActivityData? Get();

    // 超过 6 小时才重新获取；返回内容是否更新了
    Task<bool> RefreshIfStaleAsync();
}

// 社区公开的活动和卡池时间，不需要登录。存在本机，失败时继续用上次的
public sealed class ActivityService(HttpClient http, string cachePath, TimeProvider time) : IActivityService
{
    public const string Url = CommunityApi.BaseUrl + "/wiki/core/homepage/getPage";

    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(6);

    // 失败后至少隔这么久再试
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(10);

    private const string Category = "活动";

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    private readonly Lock _lock = new();
    private ActivityData? _data;
    private bool _loaded;
    private bool _running;
    private DateTimeOffset? _failedAt;

    public ActivityData? Get()
    {
        lock (_lock)
        {
            if (!_loaded)
            {
                _loaded = true;
                _data = Load();
            }

            return _data;
        }
    }

    public async Task<bool> RefreshIfStaleAsync()
    {
        var current = Get();
        var now = time.GetUtcNow();
        lock (_lock)
        {
            if (_running
                || (current is not null && IsWithin(current.UpdatedAt, MaxAge, now))
                || (_failedAt is { } failed && IsWithin(failed, RetryAfter, now)))
            {
                return false;
            }

            _running = true;
        }

        var fresh = await DownloadAsync(now);
        lock (_lock)
        {
            _running = false;
            _failedAt = fresh is null ? now : null;
            _data = fresh ?? _data;
        }

        if (fresh is not null)
        {
            Save(fresh);
        }

        return fresh is not null;
    }

    // 系统时间往回调过时当作过期
    private static bool IsWithin(DateTimeOffset at, TimeSpan age, DateTimeOffset now) => now >= at && now - at < age;

    private async Task<ActivityData?> DownloadAsync(DateTimeOffset now)
    {
        try
        {
            using var timeout = new CancellationTokenSource(RequestTimeout);
            using var request = new HttpRequestMessage(HttpMethod.Post, Url) { Content = new FormUrlEncodedContent([]) };
            request.Headers.Add("wiki_type", "9");
            request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            using var response = await http.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                Log.Warning(Category, $"获取失败：HTTP {(int)response.StatusCode}");
                return null;
            }

            var data = ActivityParser.Parse(await response.Content.ReadAsStringAsync(timeout.Token), now);
            if (data is null)
            {
                Log.Warning(Category, "返回的格式无法识别");
            }

            return data;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or InvalidOperationException)
        {
            Log.Warning(Category, "获取失败", e);
            return null;
        }
    }

    private ActivityData? Load()
    {
        try
        {
            return File.Exists(cachePath) ? ActivityParser.Read(File.ReadAllText(cachePath)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Save(ActivityData data)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
            var temp = cachePath + ".tmp-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(temp, ActivityParser.Write(data));
            File.Move(temp, cachePath, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning(Category, "保存失败", e);
        }
    }
}
