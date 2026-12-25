using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Xiyin.Core.AppUpdate;

public enum AppUpdateError
{
    Network,
    NoPackage,
    NoChecksum,
    Corrupt,
    InvalidPackage,
    NotWritable,
    ApplyFailed,
}

public sealed class AppUpdateException(AppUpdateError error, Exception? inner = null)
    : Exception(error.ToString(), inner)
{
    public AppUpdateError Error { get; } = error;
}

// 下载更新包：断点续传，下载完核对 SHA-256
public sealed class AppPackageDownloader(HttpClient http)
{
    public const string PartSuffix = ".part";
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);

    // progress 报告已下载的字节数；返回下载好的文件路径
    public async Task<string> DownloadAsync(AppAsset asset, string directory, IProgress<long>? progress, CancellationToken cancellationToken)
    {
        if (asset.Sha256 is null)
        {
            throw new AppUpdateException(AppUpdateError.NoChecksum);
        }

        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, asset.Name);
        if (File.Exists(target) && await MatchesAsync(target, asset, cancellationToken))
        {
            progress?.Report(asset.Size);
            return target;
        }

        var part = target + PartSuffix;
        var have = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (have > asset.Size)
        {
            File.Delete(part);
            have = 0;
        }

        if (have < asset.Size)
        {
            await DownloadRangeAsync(asset, part, have, progress, cancellationToken);
        }

        if (!await MatchesAsync(part, asset, cancellationToken))
        {
            File.Delete(part);
            throw new AppUpdateException(AppUpdateError.Corrupt);
        }

        File.Move(part, target, overwrite: true);
        return target;
    }

    private async Task DownloadRangeAsync(AppAsset asset, string part, long have, IProgress<long>? progress, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, asset.Url);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Xiyin", "1.0"));
            if (have > 0)
            {
                request.Headers.Range = new RangeHeaderValue(have, asset.Size - 1);
            }

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                have = 0;
            }
            else if (response.StatusCode != HttpStatusCode.PartialContent)
            {
                throw new AppUpdateException(AppUpdateError.Network);
            }

            await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var output = new FileStream(part, have == 0 ? FileMode.Create : FileMode.Append, FileAccess.Write, FileShare.None);
            var buffer = new byte[81920];
            var done = have;
            progress?.Report(done);
            while (true)
            {
                // 30 秒没有数据当作卡住
                using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                stall.CancelAfter(StallTimeout);
                int read;
                try
                {
                    read = await input.ReadAsync(buffer, stall.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new AppUpdateException(AppUpdateError.Network);
                }

                if (read == 0)
                {
                    break;
                }

                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                done += read;
                progress?.Report(done);
            }
        }
        catch (HttpRequestException e)
        {
            throw new AppUpdateException(AppUpdateError.Network, e);
        }
        catch (IOException e) when (e is not FileNotFoundException)
        {
            throw new AppUpdateException(AppUpdateError.Network, e);
        }
    }

    private static async Task<bool> MatchesAsync(string path, AppAsset asset, CancellationToken cancellationToken)
    {
        if (new FileInfo(path).Length != asset.Size)
        {
            return false;
        }

        await using var stream = File.OpenRead(path);
        var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
        return hash == asset.Sha256;
    }
}

// 安装更新：解压到程序目录下的 _update；新版本以“安装更新”模式从那里启动，
// 等旧进程都退出后把旧文件移到 _old、复制新文件，失败时全部移回
public static class AppUpdateInstaller
{
    public const string StagingFolder = "_update";
    public const string OldFolder = "_old";
    public const string DataFolder = "data";
    public const string ExeName = "Xiyin.exe";

    public static string StagingOf(string appDirectory) => Path.Combine(appDirectory, StagingFolder);

    // 程序目录能不能写（例如放在 Program Files 下时不能）
    public static bool CanWrite(string appDirectory)
    {
        try
        {
            var probe = Path.Combine(appDirectory, ".xiyin-update-test");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // 解压到 _update；包外面套了一层文件夹时去掉；跳过 data 等保留的文件夹
    public static string Stage(string zipPath, string appDirectory)
    {
        var staging = StagingOf(appDirectory);
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, recursive: true);
        }

        Directory.CreateDirectory(staging);
        var root = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            var files = zip.Entries.Where(e => e.Name.Length > 0).ToList();
            var prefix = CommonFolder(files.Select(e => e.FullName.Replace('\\', '/')));
            foreach (var entry in files)
            {
                var relative = entry.FullName.Replace('\\', '/')[prefix.Length..];
                if (IsReserved(relative))
                {
                    continue;
                }

                var destination = Path.GetFullPath(Path.Combine(staging, relative));
                if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    throw new AppUpdateException(AppUpdateError.InvalidPackage);
                }

                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                entry.ExtractToFile(destination, overwrite: true);
            }
        }
        catch (InvalidDataException e)
        {
            throw new AppUpdateException(AppUpdateError.InvalidPackage, e);
        }

        if (!File.Exists(Path.Combine(staging, ExeName)))
        {
            throw new AppUpdateException(AppUpdateError.InvalidPackage);
        }

        return staging;
    }

    // 旧进程都退出后调用；失败时旧文件全部移回再抛出
    public static void Apply(string appDirectory, string stagingDirectory)
    {
        var old = Path.Combine(appDirectory, OldFolder);
        if (Directory.Exists(old))
        {
            Directory.Delete(old, recursive: true);
        }

        var done = new List<(string Relative, bool HadOld)>();
        try
        {
            foreach (var relative in RelativeFiles(stagingDirectory))
            {
                var target = Path.Combine(appDirectory, relative);
                var hadOld = File.Exists(target);
                if (hadOld)
                {
                    var backup = Path.Combine(old, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    File.Move(target, backup);
                }

                done.Add((relative, hadOld));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(Path.Combine(stagingDirectory, relative), target, overwrite: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Rollback(appDirectory, old, done);
            throw new AppUpdateException(AppUpdateError.ApplyFailed, e);
        }

        RemoveObsolete(appDirectory, stagingDirectory, old);
    }

    // 不再需要的旧文件移到 _old，随它一起删；新版本又带上的不动，移不走的跳过
    private static void RemoveObsolete(string appDirectory, string stagingDirectory, string old)
    {
        foreach (var name in ObsoleteFiles.Names)
        {
            var target = Path.Combine(appDirectory, name);
            if (!File.Exists(target) || File.Exists(Path.Combine(stagingDirectory, name)))
            {
                continue;
            }

            try
            {
                Directory.CreateDirectory(old);
                File.Move(target, Path.Combine(old, name));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    // 新版本启动后删掉 _old 和 _update；删不掉的下次再删
    public static void Cleanup(string appDirectory)
    {
        foreach (var folder in new[] { OldFolder, StagingFolder })
        {
            try
            {
                var path = Path.Combine(appDirectory, folder);
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: true);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    // 相对路径的第一段是 data、_update、_old 时不动
    public static bool IsReserved(string relative)
    {
        var first = relative.Replace('\\', '/').TrimStart('/').Split('/')[0];
        return first.Equals(DataFolder, StringComparison.OrdinalIgnoreCase)
            || first.Equals(StagingFolder, StringComparison.OrdinalIgnoreCase)
            || first.Equals(OldFolder, StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> RelativeFiles(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(root, f))
            .Where(r => !IsReserved(r))
            .ToList();

    // 所有条目都在同一个文件夹里、且里面有程序时，返回 "文件夹/"
    private static string CommonFolder(IEnumerable<string> names)
    {
        var list = names.ToList();
        var slash = list.Count > 0 ? list[0].IndexOf('/') : -1;
        if (slash <= 0)
        {
            return "";
        }

        var prefix = list[0][..(slash + 1)];
        return list.All(n => n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            && list.Any(n => n.Equals(prefix + ExeName, StringComparison.OrdinalIgnoreCase))
            ? prefix
            : "";
    }

    private static void Rollback(string appDirectory, string old, List<(string Relative, bool HadOld)> done)
    {
        for (var i = done.Count - 1; i >= 0; i--)
        {
            var (relative, hadOld) = done[i];
            var target = Path.Combine(appDirectory, relative);
            try
            {
                if (File.Exists(target))
                {
                    File.Delete(target);
                }

                if (hadOld)
                {
                    File.Move(Path.Combine(old, relative), target);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
