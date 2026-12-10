using Microsoft.Win32;

namespace Xiyin.Core.Game;

public sealed record UninstallEntry(
    string? DisplayName,
    string? InstallLocation,
    string? DisplayIcon,
    string? UninstallString);

public interface IUninstallRegistry
{
    IReadOnlyList<UninstallEntry> FindGameEntries();
}

public sealed class WindowsUninstallRegistry : IUninstallRegistry
{
    private static readonly (RegistryHive Hive, string Path)[] Locations =
    [
        (RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
        (RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
        (RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
    ];

    public IReadOnlyList<UninstallEntry> FindGameEntries()
    {
        var result = new List<UninstallEntry>();

        foreach (var (hive, path) in Locations)
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var uninstall = baseKey.OpenSubKey(path);
            if (uninstall is null)
            {
                continue;
            }

            foreach (var name in uninstall.GetSubKeyNames())
            {
                using var app = uninstall.OpenSubKey(name);
                if (app is null)
                {
                    continue;
                }

                var displayName = app.GetValue("DisplayName") as string;
                if (!IsWutheringWaves(name, displayName))
                {
                    continue;
                }

                result.Add(new UninstallEntry(
                    displayName,
                    app.GetValue("InstallLocation") as string,
                    app.GetValue("DisplayIcon") as string,
                    app.GetValue("UninstallString") as string));
            }
        }

        return result;
    }

    private static bool IsWutheringWaves(string keyName, string? displayName) =>
        keyName.Contains("Wuthering Waves", StringComparison.OrdinalIgnoreCase)
        || displayName is "鸣潮" or "Wuthering Waves";
}