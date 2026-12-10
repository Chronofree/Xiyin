namespace Xiyin.Core.Gacha;

public static class EngineIniLogging
{
    private const string LogSection = "Core.Log";

    public static bool IsDisabled(string text)
    {
        var inLogSection = false;
        foreach (var line in text.Split('\n'))
        {
            if (TryReadSection(line, out var section))
            {
                inLogSection = section.Equals(LogSection, StringComparison.OrdinalIgnoreCase);
            }
            else if (inLogSection && IsDisablingLine(line))
            {
                return true;
            }
        }

        return false;
    }

    public static string Enable(string text)
    {
        var lines = text.Split('\n');
        var kept = new List<string>(lines.Length);
        var inLogSection = false;

        foreach (var line in lines)
        {
            if (TryReadSection(line, out var section))
            {
                inLogSection = section.Equals(LogSection, StringComparison.OrdinalIgnoreCase);
            }
            else if (inLogSection && IsDisablingLine(line))
            {
                continue;
            }

            kept.Add(line);
        }

        return string.Join('\n', kept);
    }

    private static bool TryReadSection(string line, out string section)
    {
        var trimmed = line.Trim();
        if (trimmed.Length > 2 && trimmed[0] == '[' && trimmed[^1] == ']')
        {
            section = trimmed[1..^1].Trim();
            return true;
        }

        section = string.Empty;
        return false;
    }

    private static bool IsDisablingLine(string line)
    {
        var equals = line.IndexOf('=');
        if (equals <= 0 || !line[..equals].Trim().Equals("Global", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var value = line[(equals + 1)..].Trim();
        return value.Equals("off", StringComparison.OrdinalIgnoreCase)
            || value.Equals("none", StringComparison.OrdinalIgnoreCase);
    }
}