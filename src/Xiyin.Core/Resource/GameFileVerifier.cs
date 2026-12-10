namespace Xiyin.Core.Resource;

// 按清单核对游戏文件：先比大小，再算 MD5；分块的大文件逐块核对，发现坏块就停
public static class GameFileVerifier
{
    // 进度按读过的字节计；文件不对时把剩下的字节一次记上
    public static async Task<bool> IsIntactAsync(
        ResourceFile file, string path, TransferProgress progress, CancellationToken cancellationToken)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != file.Size)
        {
            progress.AddDownloaded(file.Size);
            return false;
        }

        await using var stream = FileHash.OpenRead(path);
        if (file.Chunks.Count == 0)
        {
            var md5 = await FileHash.Md5Async(stream, 0, file.Size, cancellationToken);
            progress.AddDownloaded(file.Size);
            return md5 == file.Md5;
        }

        long checkedBytes = 0;
        foreach (var chunk in file.Chunks)
        {
            var md5 = await FileHash.Md5Async(stream, chunk.Start, chunk.Length, cancellationToken);
            progress.AddDownloaded(chunk.Length);
            checkedBytes += chunk.Length;
            if (md5 != chunk.Md5)
            {
                progress.AddDownloaded(file.Size - checkedBytes);
                return false;
            }
        }

        return true;
    }
}
