namespace Xiyin.Core.Resource;

public enum ResourceOperation
{
    Repair,
    Update,
    Predownload,
    Install,
}

public enum ResourceStage
{
    Preparing,
    Downloading,
    Patching,
    Verifying,
    Replacing,
    Recording,

    // 续传前核对已下载的部分
    Inspecting,
}

public enum ResourceTaskStatus
{
    Running,
    Paused,
    Completed,
    Failed,
}

public enum ResourceError
{
    None,
    Network,
    DiskFull,
    FileInUse,
    VerifyFailed,
    PatchFailed,
    GameNotFound,
    GameRunning,
    LauncherRunning,
    VersionMismatch,
    Unknown,
}

// PausedByGame：因游戏运行自动暂停；只在后台进程里有值，不发给界面
public sealed record ResourceProgress(
    ResourceOperation Operation,
    string? TargetVersion,
    ResourceTaskStatus Status,
    ResourceStage Stage,
    TransferSnapshot Transfer,
    ResourceError Error = ResourceError.None,
    string? ErrorDetail = null,
    int? AffectedFiles = null,
    bool PausedByGame = false);

// 任务出错，Detail 一般是出错的文件
public sealed class ResourceTaskException(ResourceError error, string? detail = null, Exception? inner = null)
    : Exception($"{error}: {detail}", inner)
{
    public ResourceError Error { get; } = error;

    public string? Detail { get; } = detail;
}

// 下载内容核对不通过
public sealed class ResourceVerifyException(string message) : Exception(message);

public static class ResourceErrors
{
    private const int ErrorSharingViolation = 0x20;
    private const int ErrorLockViolation = 0x21;
    private const int ErrorHandleDiskFull = 0x27;
    private const int ErrorDiskFull = 0x70;

    public static ResourceError Classify(Exception exception) => exception switch
    {
        ResourceTaskException task => task.Error,
        ResourceVerifyException => ResourceError.VerifyFailed,
        HttpRequestException or HttpIOException or TimeoutException or OperationCanceledException => ResourceError.Network,
        UnauthorizedAccessException => ResourceError.FileInUse,
        IOException io => (io.HResult & 0xFFFF) switch
        {
            ErrorDiskFull or ErrorHandleDiskFull => ResourceError.DiskFull,
            ErrorSharingViolation or ErrorLockViolation => ResourceError.FileInUse,
            _ => ResourceError.Unknown,
        },
        _ => ResourceError.Unknown,
    };

    // 网络和核对出错可以重试，磁盘满、文件被占用重试也没用
    public static bool IsRetryable(Exception exception) =>
        Classify(exception) is ResourceError.Network or ResourceError.VerifyFailed;
}
