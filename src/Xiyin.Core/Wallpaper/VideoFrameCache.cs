using System.Security.Cryptography;
using System.Text;

namespace Xiyin.Core.Wallpaper;

public static class VideoFrameCache
{
    /// <summary>第一帧图片的保存路径</summary>
    public static string PathFor(string directory, string videoPath, DateTime lastWriteUtc, long length)
    {
        var key = $"{Path.GetFullPath(videoPath).ToLowerInvariant()}|{lastWriteUtc.Ticks}|{length}";

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16].ToLowerInvariant();

        return Path.Combine(directory, hash + ".jpg");
    }

    public static void DeleteAllExcept(string directory, string keepPath)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var file in Directory.GetFiles(directory))
        {
            if (string.Equals(file, keepPath, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // 文件被占用
            }
        }
    }
}