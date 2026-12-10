using System.Globalization;
using System.Text;

namespace Xiyin.Core.Gacha;

public enum GachaLinkStatus
{
    Found,

    LoggingDisabled,

    LogNotFound,

    LogUnreadable,

    LinkNotFound,
}

public sealed record GachaLinkResult(GachaLinkStatus Status, GachaLink? Link = null);

public interface IGachaLogReader
{
    GachaLinkResult FindLink(string gameDirectory);

    bool IsLoggingDisabled(string gameDirectory);

    string? EnableLogging(string gameDirectory);
}

public sealed class GachaLogReader(TimeProvider time) : IGachaLogReader
{
    public static string ClientLogPath(string gameDirectory) =>
        Path.Combine(gameDirectory, "Client", "Saved", "Logs", "Client.log");

    public static string EngineIniPath(string gameDirectory) =>
        Path.Combine(gameDirectory, "Client", "Saved", "Config", "WindowsNoEditor", "Engine.ini");

    public GachaLinkResult FindLink(string gameDirectory)
    {
        if (IsLoggingDisabled(gameDirectory))
        {
            return new GachaLinkResult(GachaLinkStatus.LoggingDisabled);
        }

        var path = ClientLogPath(gameDirectory);
        if (!File.Exists(path))
        {
            return new GachaLinkResult(GachaLinkStatus.LogNotFound);
        }

        byte[] raw;
        try
        {
            raw = ReadShared(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new GachaLinkResult(GachaLinkStatus.LogUnreadable);
        }

        var link = GachaLinkParser.FindLast(Encoding.UTF8.GetString(GameLogDecoder.Decode(raw)))
            ?? GachaLinkParser.FindLast(Encoding.UTF8.GetString(raw));

        return link is null
            ? new GachaLinkResult(GachaLinkStatus.LinkNotFound)
            : new GachaLinkResult(GachaLinkStatus.Found, link);
    }

    public bool IsLoggingDisabled(string gameDirectory)
    {
        var path = EngineIniPath(gameDirectory);
        return File.Exists(path) && EngineIniLogging.IsDisabled(ReadIni(path).Text);
    }

    public string? EnableLogging(string gameDirectory)
    {
        var path = EngineIniPath(gameDirectory);
        if (!File.Exists(path))
        {
            return null;
        }

        var ini = ReadIni(path);
        var enabled = EngineIniLogging.Enable(ini.Text);
        if (enabled == ini.Text)
        {
            return null;
        }

        var stamp = time.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var backup = $"{path}.xiyin-{stamp}.bak";
        File.Copy(path, backup, overwrite: false);

        File.WriteAllBytes(path, [.. ini.Preamble, .. ini.Encoding.GetBytes(enabled)]);
        return backup;
    }

    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static IniFile ReadIni(string path)
    {
        var bytes = File.ReadAllBytes(path);
        Encoding encoding = new UTF8Encoding(false);
        var preamble = 0;

        if (bytes is [0xEF, 0xBB, 0xBF, ..])
        {
            preamble = 3;
        }
        else if (bytes is [0xFF, 0xFE, ..])
        {
            encoding = new UnicodeEncoding(bigEndian: false, byteOrderMark: false);
            preamble = 2;
        }
        else if (bytes is [0xFE, 0xFF, ..])
        {
            encoding = new UnicodeEncoding(bigEndian: true, byteOrderMark: false);
            preamble = 2;
        }

        return new IniFile(encoding, bytes[..preamble], encoding.GetString(bytes, preamble, bytes.Length - preamble));
    }

    private sealed record IniFile(Encoding Encoding, byte[] Preamble, string Text);
}