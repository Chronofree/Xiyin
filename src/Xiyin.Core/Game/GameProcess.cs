using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Xiyin.Core.Game;

public interface IProcessRunner
{
    void Start(string fileName, string arguments, string workingDirectory);
}

public sealed class ShellProcessRunner : IProcessRunner
{
    public void Start(string fileName, string arguments, string workingDirectory)
    {
        using var _ = Process.Start(new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
            UseShellExecute = true,
        });
    }
}

public interface IGameProcessMonitor
{
    bool IsRunning();

    string? GetRunningGameDirectory();

    IReadOnlyList<int> GetProcessIds();

    DateTimeOffset? GetStartTime(int processId);
}

public sealed class GameProcessMonitor : IGameProcessMonitor
{
    private const string ProcessName = "Client-Win64-Shipping";

    public bool IsRunning()
    {
        var processes = Process.GetProcessesByName(ProcessName);
        foreach (var process in processes)
        {
            process.Dispose();
        }

        return processes.Length > 0;
    }

    public string? GetRunningGameDirectory()
    {
        foreach (var process in Process.GetProcessesByName(ProcessName))
        {
            using (process)
            {
                var path = NativeProcess.GetPath(process.Id);
                if (path is not null)
                {
                    return GameDirectory.FromGameExecutable(path);
                }
            }
        }

        return null;
    }

    public IReadOnlyList<int> GetProcessIds()
    {
        var processes = Process.GetProcessesByName(ProcessName);
        var ids = new int[processes.Length];
        for (var i = 0; i < processes.Length; i++)
        {
            ids[i] = processes[i].Id;
            processes[i].Dispose();
        }

        return ids;
    }

    public DateTimeOffset? GetStartTime(int processId) => NativeProcess.GetStartTime(processId);

    internal static class NativeProcess
    {
        private const uint ProcessQueryLimitedInformation = 0x1000;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref uint size);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);

        public static string? GetPath(int processId)
        {
            var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
            if (handle == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var buffer = new StringBuilder(1024);
                var size = (uint)buffer.Capacity;
                return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : null;
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        public static DateTimeOffset? GetStartTime(int processId)
        {
            var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
            if (handle == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                return GetProcessTimes(handle, out var creation, out _, out _, out _)
                    ? DateTimeOffset.FromFileTime(creation).ToUniversalTime()
                    : null;
            }
            finally
            {
                CloseHandle(handle);
            }
        }
    }
}