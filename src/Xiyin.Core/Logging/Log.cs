using System.Diagnostics;

namespace Xiyin.Core.Logging;

// 全局日志入口：调试时同时写到输出窗口；Start 之前只写输出窗口
public static class Log
{
    private static readonly TimeSpan ShutdownWait = TimeSpan.FromSeconds(3);

    private static AppLog? _current;
    private static int _hooked;

    // 进程启动时调用：清理过期日志，写一行启动信息
    public static void Start(string folder, string role, string version, TimeProvider? time = null)
    {
        time ??= TimeProvider.System;
        LogFiles.RemoveExpired(folder, DateOnly.FromDateTime(time.GetLocalNow().DateTime));
        Interlocked.Exchange(ref _current, new AppLog(folder, role, time))?.Dispose();
        Info("启动", $"汐音 {version} · {Environment.OSVersion.VersionString} · {role}");
        Hook();
    }

    public static void Info(string category, string message) => Write(LogSeverity.Info, category, message, null);

    public static void Warning(string category, string message, Exception? exception = null) =>
        Write(LogSeverity.Warning, category, message, exception);

    public static void Error(string category, string message, Exception? exception = null) =>
        Write(LogSeverity.Error, category, message, exception);

    // 等已排队的内容写完，导出前调用
    public static void Flush() => Volatile.Read(ref _current)?.Flush(ShutdownWait);

    // 进程退出前调用：写完并关闭
    public static void Shutdown() => Interlocked.Exchange(ref _current, null)?.Dispose();

    // 记录未处理的异常，进程退出时写完；只挂一次
    private static void Hook()
    {
        if (Interlocked.Exchange(ref _hooked, 1) != 0)
        {
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Error("崩溃", "未处理的异常", e.ExceptionObject as Exception);
            Flush();
        };
        TaskScheduler.UnobservedTaskException += (_, e) => Warning("崩溃", "后台任务的异常没有被处理", e.Exception);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Shutdown();
    }

    private static void Write(LogSeverity severity, string category, string message, Exception? exception)
    {
        Debug.WriteLine(exception is null ? $"[汐音·{category}] {message}" : $"[汐音·{category}] {message}：{exception.GetType().Name}");
        Volatile.Read(ref _current)?.Write(severity, category, message, exception);
    }
}
