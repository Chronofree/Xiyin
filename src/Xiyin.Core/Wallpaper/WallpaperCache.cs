using System.Security.Cryptography;
using System.Text;

namespace Xiyin.Core.Wallpaper;

/// <summary>
/// 壁纸文件的本地缓存
/// 文件名是下载地址的哈希值加原扩展名：同一地址只下载一次
/// </summary>
public sealed class WallpaperCache(HttpClient http, string directory)
{
    // 子文件夹里的缓存：清理和查找都只管自己的文件夹，互不影响
    public WallpaperCache Subfolder(string name) => new(http, Path.Combine(directory, name));

    // 缓存里最新的一个文件，离线启动时用
    public string? FindLatest()
    {
        if (!Directory.Exists(directory))
        {
            return null;
        }

        return Directory.GetFiles(directory)
            .Where(file => !file.EndsWith(".download", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    public string? TryGetCached(string url)
    {
        var path = PathFor(url);
        return File.Exists(path) ? path : null;
    }

    public async Task<string?> GetOrDownloadAsync(string url, CancellationToken cancellationToken = default)
    {
        var path = PathFor(url);
        if (File.Exists(path))
        {
            return path;
        }

        Directory.CreateDirectory(directory);

        var temp = path + ".download";
        try
        {
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();

            await using (var file = File.Create(temp))
            {
                await response.Content.CopyToAsync(file, cancellationToken);
            }

            File.Move(temp, path, overwrite: true);
            return path;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            TryDelete(temp);
            throw;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or TaskCanceledException)
        {
            TryDelete(temp);
            return null;
        }
    }

    /// <summary>删除缓存里除了这些地址以外的所有文件（换期后清理旧壁纸）。</summary>
    public void DeleteAllExcept(params string[] keepUrls)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        var keep = keepUrls.Select(PathFor).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.GetFiles(directory))
        {
            if (!keep.Contains(file))
            {
                TryDelete(file);
            }
        }
    }

    private string PathFor(string url)
    {
        // SHA-256 取前 16 位十六进制
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..16].ToLowerInvariant();
        var extension = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? Path.GetExtension(uri.AbsolutePath) : "";
        if (extension.Length is 0 or > 6)
        {
            extension = ".bin";
        }

        return Path.Combine(directory, hash + extension.ToLowerInvariant());
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 文件正被占用
        }
    }
}