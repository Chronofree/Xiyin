using System.Globalization;

namespace Xiyin.Core.AppUpdate;

// “安装更新”模式的启动参数：--apply-update <程序目录> --wait <进程号,...>
public sealed record ApplyUpdateRequest(string AppDirectory, IReadOnlyList<int> WaitFor)
{
    public const string Argument = "--apply-update";
    public const string WaitArgument = "--wait";

    // 新版本启动后带上，表示刚更新完；失败回到旧版本时带 --update-failed
    public const string UpdatedArgument = "--updated";
    public const string FailedArgument = "--update-failed";

    public IReadOnlyList<string> ToArguments() =>
        [Argument, AppDirectory, WaitArgument, string.Join(",", WaitFor.Select(p => p.ToString(CultureInfo.InvariantCulture)))];

    public static bool IsRequested(IReadOnlyList<string> args) =>
        args.Any(a => a.Equals(Argument, StringComparison.OrdinalIgnoreCase));

    public static ApplyUpdateRequest? Parse(IReadOnlyList<string> args)
    {
        var directory = ValueAfter(args, Argument);
        if (string.IsNullOrWhiteSpace(directory))
        {
            return null;
        }

        var pids = (ValueAfter(args, WaitArgument) ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : -1)
            .Where(p => p > 0)
            .ToList();
        return new ApplyUpdateRequest(directory, pids);
    }

    private static string? ValueAfter(IReadOnlyList<string> args, string name)
    {
        for (var i = 0; i < args.Count - 1; i++)
        {
            if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }
}
