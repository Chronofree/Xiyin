namespace Xiyin.Core.Game;

public enum GraphicsApi
{
    DirectX12,
    DirectX11,
}

public enum LaunchProgram
{
    Default,
    Custom,
}

public sealed record LaunchOptions(
    GraphicsApi GraphicsApi,
    string? ExtraArguments,
    string? PreferredBundle = null,
    LaunchProgram Program = LaunchProgram.Default,
    string? CustomProgramPath = null);

public enum GameLaunchResult
{
    Started,
    AlreadyRunning,
    GameNotFound,
    BundleNotFound,
    CustomProgramNotFound,
    Cancelled,
    Failed,
}

public sealed record LaunchOutcome(
    GameLaunchResult Result,
    ResourceBundle? Bundle = null,
    bool HasOtherBundles = false,
    string? ProgramPath = null);

public sealed record LaunchTarget(string FileName, string WorkingDirectory);

public static class LaunchCommand
{
    public const string BundleArgumentPrefix = "-krqlv=";

    public static bool HasBundleArgument(string? extraArguments) =>
        extraArguments?.Contains(BundleArgumentPrefix, StringComparison.OrdinalIgnoreCase) == true;

    public static string BuildArguments(LaunchOptions options, ResourceBundle? bundle = null)
    {
        var parts = new List<string>();

        parts.Add(options.GraphicsApi == GraphicsApi.DirectX11 ? "-dx11" : "-dx12");

        if (bundle is not null && !HasBundleArgument(options.ExtraArguments))
        {
            parts.Add(BundleArgumentPrefix + bundle.LaunchValue);
        }

        if (!string.IsNullOrWhiteSpace(options.ExtraArguments))
        {
            parts.Add(options.ExtraArguments.Trim());
        }

        return string.Join(' ', parts);
    }

    public static LaunchTarget? ResolveProgram(LaunchOptions options, string gameDirectory, Func<string, bool> fileExists)
    {
        if (options.Program == LaunchProgram.Default)
        {
            return new LaunchTarget(Path.Combine(gameDirectory, GameDirectory.StartExeName), gameDirectory);
        }

        var path = options.CustomProgramPath?.Trim();
        if (string.IsNullOrEmpty(path)
            || !Path.IsPathFullyQualified(path)
            || !string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase)
            || !fileExists(path))
        {
            return null;
        }

        return new LaunchTarget(path, Path.GetDirectoryName(path)!);
    }
}