namespace Xiyin.Core.Game;

public static class GameDirectory
{
    public const string GameFolderName = "Wuthering Waves Game";
    public const string StartExeName = "Wuthering Waves.exe";

    
    public static bool IsValid(string? directory) =>
        !string.IsNullOrWhiteSpace(directory)
        && File.Exists(Path.Combine(directory, StartExeName))
        && Directory.Exists(Path.Combine(directory, "Client"));

    public static string? Normalize(string selected)
    {
        if (IsValid(selected))
        {
            return Path.GetFullPath(selected);
        }

        var inner = Path.Combine(selected, GameFolderName);
        return IsValid(inner) ? Path.GetFullPath(inner) : null;
    }

    public static string? FromUninstallEntry(UninstallEntry entry)
    {
        string?[] candidates =
        [
            entry.InstallLocation,
            DirectoryOf(entry.DisplayIcon),
            DirectoryOf(entry.UninstallString),
        ];

        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            var directory = Normalize(candidate);
            if (directory is not null)
            {
                return directory;
            }
        }

        return null;
    }

    public static string? DirectoryOf(string? commandOrPath)
    {
        if (string.IsNullOrWhiteSpace(commandOrPath))
        {
            return null;
        }

        var text = commandOrPath.Trim();
        if (text.StartsWith('"'))
        {
            var end = text.IndexOf('"', 1);
            text = end > 0 ? text[1..end] : text.Trim('"');
        }
        else
        {
            var exe = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exe >= 0)
            {
                text = text[..(exe + 4)];
            }
        }

        return Path.GetDirectoryName(text);
    }

    public static string? FromGameExecutable(string executablePath)
    {
        var win64 = new FileInfo(executablePath).Directory;
        var client = win64?.Parent?.Parent;
        if (client is null || !client.Name.Equals("Client", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return client.Parent?.FullName;
    }
}