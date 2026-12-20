using System.ComponentModel;
using Xiyin.Core.Logging;
using Xiyin.Core.Storage;

namespace Xiyin.Core.Game;

public interface IGameLauncher
{
    LaunchOptions GetOptions();

    void SaveOptions(LaunchOptions options);

    IReadOnlyList<ResourceBundle> GetInstalledBundles();

    LaunchOutcome Launch();
}

public sealed class GameLauncher(
    IGameLocator locator,
    ISettingStore settings,
    IProcessRunner runner,
    IGameProcessMonitor monitor,
    IGameInstallStore installs) : IGameLauncher
{
    private const int ErrorCancelled = 1223;

    public LaunchOptions GetOptions()
    {
        var api = Enum.TryParse<GraphicsApi>(settings.Get(SettingKeys.LaunchGraphicsApi), out var parsed)
            ? parsed
            : GraphicsApi.DirectX12;
        var program = Enum.TryParse<LaunchProgram>(settings.Get(SettingKeys.LaunchProgram), out var mode)
            ? mode
            : LaunchProgram.Default;
        var custom = settings.Get(SettingKeys.LaunchCustomProgram);
        return new LaunchOptions(
            api,
            settings.Get(SettingKeys.LaunchExtraArguments),
            settings.Get(SettingKeys.LaunchBundle),
            program,
            string.IsNullOrWhiteSpace(custom) ? null : custom);
    }

    public void SaveOptions(LaunchOptions options)
    {
        settings.Set(SettingKeys.LaunchGraphicsApi, options.GraphicsApi.ToString());
        settings.Set(SettingKeys.LaunchExtraArguments, options.ExtraArguments ?? "");
        settings.Set(SettingKeys.LaunchBundle, options.PreferredBundle ?? "");
        settings.Set(SettingKeys.LaunchProgram, options.Program.ToString());
        settings.Set(SettingKeys.LaunchCustomProgram, options.CustomProgramPath ?? "");
    }

    public IReadOnlyList<ResourceBundle> GetInstalledBundles()
    {
        return installs.Get()?.Bundles ?? [];
    }

    public LaunchOutcome Launch()
    {
        var outcome = TryLaunch();
        if (outcome.Result == GameLaunchResult.Started)
        {
            Log.Info("游戏", $"启动游戏：{outcome.Bundle?.Name}".TrimEnd('：'));
        }
        else
        {
            Log.Warning("游戏", $"没有启动游戏：{outcome.Result}");
        }

        return outcome;
    }

    private LaunchOutcome TryLaunch()
    {
        if (monitor.IsRunning())
        {
            return new LaunchOutcome(GameLaunchResult.AlreadyRunning);
        }

        var directory = locator.Locate();
        if (directory is null)
        {
            return new LaunchOutcome(GameLaunchResult.GameNotFound);
        }

        var options = GetOptions();
        var target = LaunchCommand.ResolveProgram(options, directory, File.Exists);
        if (target is null)
        {
            return new LaunchOutcome(GameLaunchResult.CustomProgramNotFound, ProgramPath: options.CustomProgramPath);
        }

        IReadOnlyList<ResourceBundle> installed = installs.Get()?.Bundles ?? [];
        var bundle = ResourceBundles.ChooseDefault(installed, options.PreferredBundle);

        if (bundle is null && !LaunchCommand.HasBundleArgument(options.ExtraArguments))
        {
            return new LaunchOutcome(GameLaunchResult.BundleNotFound);
        }

        var arguments = LaunchCommand.BuildArguments(options, bundle);

        try
        {
            runner.Start(target.FileName, arguments, target.WorkingDirectory);
            return new LaunchOutcome(GameLaunchResult.Started, bundle, installed.Count > 1);
        }
        catch (Win32Exception e) when (e.NativeErrorCode == ErrorCancelled)
        {
            return new LaunchOutcome(GameLaunchResult.Cancelled);
        }
        catch (Win32Exception e)
        {
            Log.Warning("游戏", "启动游戏出错", e);
            return new LaunchOutcome(GameLaunchResult.Failed);
        }
    }
}