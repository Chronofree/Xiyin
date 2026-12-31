using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Fakes;

public sealed class FakeGachaLogReader : IGachaLogReader
{
    public GachaLinkResult Result { get; set; } = new(GachaLinkStatus.LinkNotFound);

    public string? LastDirectory { get; private set; }

    public string? Backup { get; set; }

    public Exception? EnableError { get; set; }

    public int EnableCalls { get; private set; }

    public GachaLinkResult FindLink(string gameDirectory)
    {
        LastDirectory = gameDirectory;
        return Result;
    }

    public bool IsLoggingDisabled(string gameDirectory) => Result.Status == GachaLinkStatus.LoggingDisabled;

    public string? EnableLogging(string gameDirectory)
    {
        EnableCalls++;
        if (EnableError is not null)
        {
            throw EnableError;
        }

        return Backup;
    }
}
