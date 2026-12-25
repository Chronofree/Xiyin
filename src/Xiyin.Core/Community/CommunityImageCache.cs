using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Xiyin.Core.Logging;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Community;

// 签到物品图标等官方图片：第一次用时下载，之后从本机缓存读
public sealed class CommunityImageCache
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int MaxConcurrent = 3;

    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

    private static readonly string[] KnownExtensions = [".png", ".jpg", ".jpeg", ".webp", ".gif"];

    private readonly HttpClient _http;
    private readonly string _directory;
    private readonly TimeSpan _retryDelay;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _gate = new(MaxConcurrent);
    private readonly ConcurrentDictionary<string, Lazy<Task<string?>>> _pending = new();

    public CommunityImageCache(HttpClient http, string directory, TimeSpan? retryDelay = null, TimeProvider? time = null)
    {
        _http = http;
        _directory = directory;
        _retryDelay = retryDelay ?? TimeSpan.FromSeconds(1);
        _time = time ?? TimeProvider.System;
    }

    public static bool IsSupported(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    // 文件名由地址的哈希决定，同一地址总是同一个文件
    public static string FileName(string url)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..16].ToLowerInvariant();
        var extension = Uri.TryCreate(url, UriKind.Absolute, out var uri)
            ? Path.GetExtension(uri.AbsolutePath).ToLowerInvariant()
            : "";
        return hash + (KnownExtensions.Contains(extension) ? extension : ".img");
    }

    // 下载失败或地址不支持时返回 null
    public Task<string?> GetAsync(string url)
    {
        if (!IsSupported(url))
        {
            return Task.FromResult<string?>(null);
        }

        var path = Path.Combine(_directory, FileName(url));
        if (File.Exists(path))
        {
            CacheFiles.MarkUsed(path, _time.GetUtcNow());
            return Task.FromResult<string?>(path);
        }

        return _pending.GetOrAdd(url, key => new Lazy<Task<string?>>(() => DownloadAsync(key, path))).Value;
    }

    // 同时最多下载 3 个，排队的时间不算进超时；失败后再试一次
    private async Task<string?> DownloadAsync(string url, string path)
    {
        await _gate.WaitAsync();
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return await DownloadOnceAsync(url, path);
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
                {
                    Log.Warning("图片", $"第 {attempt} 次下载失败：{url}", e);
                    if (attempt >= 2)
                    {
                        return null;
                    }
                }

                await Task.Delay(_retryDelay);
            }
        }
        finally
        {
            _gate.Release();
            _pending.TryRemove(url, out _);
        }
    }

    private async Task<string?> DownloadOnceAsync(string url, string path)
    {
        using var timeout = new CancellationTokenSource(RequestTimeout);
        var bytes = await _http.GetByteArrayAsync(url, timeout.Token);
        if (bytes.Length == 0 || bytes.Length > MaxBytes)
        {
            Log.Warning("图片", $"大小不对（{bytes.Length} 字节），不保存：{url}");
            return null;
        }

        Directory.CreateDirectory(_directory);
        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        await File.WriteAllBytesAsync(temp, bytes);
        File.Move(temp, path, overwrite: true);
        return path;
    }
}
