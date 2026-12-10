using System.Security.Cryptography;
using System.Text;

namespace Xiyin.Core.Screenshot;

public static class ThumbnailCache
{
    public const int Width = 480;

    public static string PathFor(string directory, ScreenshotItem item) =>
        Path.Combine(directory, NameFor(item));

    public static string NameFor(ScreenshotItem item)
    {
        var key = $"{Path.GetFullPath(item.FilePath).ToLowerInvariant()}|{item.LastWriteUtc.Ticks}|{item.Length}|{Width}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16].ToLowerInvariant();
        return hash + ".jpg";
    }

    public static bool IsCacheFile(string path)
    {
        var name = Path.GetFileName(path);
        return name.Length == 20
               && name.EndsWith(".jpg", StringComparison.Ordinal)
               && name[..16].All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    }

    public static IReadOnlyList<string> Stale(string directory, IEnumerable<ScreenshotItem> items)
    {
        if (!Directory.Exists(directory))
        {
            return Array.Empty<string>();
        }

        var keep = new HashSet<string>(items.Select(NameFor), StringComparer.OrdinalIgnoreCase);
        return Directory.EnumerateFiles(directory)
            .Where(file => IsCacheFile(file) && !keep.Contains(Path.GetFileName(file)))
            .ToList();
    }

    public static int DeleteStale(string directory, IEnumerable<ScreenshotItem> items)
    {
        var deleted = 0;
        foreach (var file in Stale(directory, items))
        {
            try
            {
                File.Delete(file);
                deleted++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // 正在被读取
            }
        }

        return deleted;
    }
}