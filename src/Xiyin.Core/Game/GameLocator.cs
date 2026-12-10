using Xiyin.Core.Storage;

namespace Xiyin.Core.Game;

public sealed class GameLocator(
    ISettingStore settings,
    IUninstallRegistry registry,
    IGameProcessMonitor monitor) : IGameLocator
{
    public string? Locate()
    {
        var saved = settings.Get(SettingKeys.GameDirectory);
        if (GameDirectory.IsValid(saved))
        {
            return saved;
        }

        foreach (var entry in registry.FindGameEntries())
        {
            var directory = GameDirectory.FromUninstallEntry(entry);
            if (directory is not null)
            {
                settings.Set(SettingKeys.GameDirectory, directory);
                return directory;
            }
        }

        var running = monitor.GetRunningGameDirectory();
        if (running is not null && GameDirectory.Normalize(running) is { } fromProcess)
        {
            settings.Set(SettingKeys.GameDirectory, fromProcess);
            return fromProcess;
        }

        return null;
    }

    public string? SetFromUserSelection(string selectedDirectory)
    {
        var directory = GameDirectory.Normalize(selectedDirectory);
        if (directory is not null)
        {
            settings.Set(SettingKeys.GameDirectory, directory);
        }

        return directory;
    }
}