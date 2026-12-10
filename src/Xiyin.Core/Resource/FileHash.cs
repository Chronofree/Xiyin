using System.Security.Cryptography;

namespace Xiyin.Core.Resource;

public static class FileHash
{
    private const int BufferSize = 1024 * 1024;

    public static async Task<string> Md5Async(Stream stream, long start, long length, CancellationToken cancellationToken)
    {
        using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        var buffer = new byte[(int)Math.Min(BufferSize, Math.Max(length, 1))];
        stream.Position = start;
        var left = length;
        while (left > 0)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), cancellationToken);
            if (read == 0)
            {
                break;
            }

            md5.AppendData(buffer, 0, read);
            left -= read;
        }

        return Convert.ToHexStringLower(md5.GetHashAndReset());
    }

    // 文件不存在时返回 null；允许其他程序同时读写
    public static async Task<string?> Md5OfFileAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        await using var stream = OpenRead(path);
        return await Md5Async(stream, 0, stream.Length, cancellationToken);
    }

    public static FileStream OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, BufferSize, useAsync: true);
}
