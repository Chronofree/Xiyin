using System.Globalization;
using System.IO.Compression;

namespace Xiyin.Core.Logging;

public enum LogSeverity
{
    Info,
    Warning,
    Error,
}

// 进程类型，也是日志文件名的前缀
public static class LogRoles
{
    public const string Ui = "ui";
    public const string Background = "background";
    public const string Update = "update";
}

// 日志文件：<进程>-<yyyyMMdd>.log，按天分开；清理、统计、导出
public static class LogFiles
{
    public const int RetentionDays = 14;
    public const long MaxFileBytes = 5 * 1024 * 1024;
    public const int ExportDays = 3;

    private const string Extension = ".log";
    private const string DateFormat = "yyyyMMdd";

    public static string PathFor(string folder, string role, DateTimeOffset time) =>
        Path.Combine(folder, $"{role}-{time.ToString(DateFormat, CultureInfo.InvariantCulture)}{Extension}");

    // 文件名里的日期；不是日志文件时为 null
    public static DateOnly? DateOf(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        var dash = name.LastIndexOf('-');
        return string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase)
            && dash > 0
            && DateOnly.TryParseExact(name[(dash + 1)..], DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date
                : null;
    }

    public static IReadOnlyList<string> All(string folder) =>
        Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*" + Extension).Where(f => DateOf(f) is not null).ToList()
            : [];

    // 删除超过保留天数的日志，返回删除的文件数
    public static int RemoveExpired(string folder, DateOnly today, int days = RetentionDays) =>
        Delete(All(folder).Where(f => DateOf(f) <= today.AddDays(-days)));

    // 手动清理：今天的文件还在写入，保留
    public static int Clear(string folder, DateOnly today) =>
        Delete(Clearable(folder, today));

    // 全部日志的文件数和大小；传入 today 时只算手动清理能删掉的
    public static (int Files, long Bytes) Usage(string folder, DateOnly? today = null)
    {
        var files = today is { } day ? Clearable(folder, day) : All(folder);
        long bytes = 0;
        var count = 0;
        foreach (var file in files)
        {
            try
            {
                bytes += new FileInfo(file).Length;
                count++;
            }
            catch (IOException)
            {
            }
        }

        return (count, bytes);
    }

    // 把最近几天的日志打包成 zip，返回打包的文件数；没有日志时不生成
    public static int Export(string folder, string zipPath, DateOnly today, int days = ExportDays)
    {
        var files = All(folder)
            .Where(f => DateOf(f) > today.AddDays(-days))
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (files.Count == 0)
        {
            return 0;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(zipPath))!);
        File.Delete(zipPath);
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var file in files)
        {
            using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var output = zip.CreateEntry(Path.GetFileName(file)).Open();
            input.CopyTo(output);
        }

        return files.Count;
    }

    private static IEnumerable<string> Clearable(string folder, DateOnly today) =>
        All(folder).Where(f => DateOf(f) != today);

    // 删不掉的跳过
    private static int Delete(IEnumerable<string> files)
    {
        var count = 0;
        foreach (var file in files)
        {
            try
            {
                File.Delete(file);
                count++;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return count;
    }
}
