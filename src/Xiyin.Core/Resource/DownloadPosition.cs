using System.Globalization;

namespace Xiyin.Core.Resource;

// 暂停时没下完的那一块下载到了哪里，记在“文件名.xydl.pos”；不分块的文件当作第 0 块
internal sealed record DownloadPosition(int Block, long Bytes)
{
    private const string Suffix = ".pos";

    // 没有记录或内容不对时返回 null
    public static DownloadPosition? Read(string partPath)
    {
        try
        {
            var path = partPath + Suffix;
            if (!File.Exists(path) || !File.Exists(partPath))
            {
                return null;
            }

            var parts = File.ReadAllText(path).Split(' ');
            return parts.Length == 2
                && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var block)
                && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var bytes)
                && bytes > 0
                && bytes <= new FileInfo(partPath).Length
                ? new DownloadPosition(block, bytes)
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // 存不下来时只是下次从这一块的开头重下
    public static void Save(string partPath, int block, long bytes)
    {
        if (bytes <= 0)
        {
            Clear(partPath);
            return;
        }

        try
        {
            File.WriteAllText(partPath + Suffix, string.Create(CultureInfo.InvariantCulture, $"{block} {bytes}"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Clear(partPath);
        }
    }

    public static void Clear(string partPath) => SafeFile.TryDelete(partPath + Suffix);

    // 这一块已有多少字节，不是这一块时为 0
    public static long BytesOf(DownloadPosition? position, int block, long length) =>
        position is not null && position.Block == block && position.Bytes <= length ? position.Bytes : 0;
}
