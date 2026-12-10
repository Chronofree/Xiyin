using System.Text;
using Xiyin.Core.Gacha;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Gacha;

public sealed class GachaLogReaderTests : IDisposable
{
    private readonly string _game =
        Path.Combine(Path.GetTempPath(), "xiyin-tests", Guid.NewGuid().ToString("N"));

    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 11, 17, 7, 8, 9, TimeSpan.Zero))
    {
        Zone = TimeZoneInfo.CreateCustomTimeZone("UTC+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8"),
    };

    private readonly GachaLogReader _reader;

    public GachaLogReaderTests()
    {
        Directory.CreateDirectory(_game);
        _reader = new GachaLogReader(_time);
    }

    public void Dispose() => Directory.Delete(_game, recursive: true);

    [Fact]
    public void 没有日志文件_LogNotFound()
    {
        Assert.Equal(GachaLinkStatus.LogNotFound, _reader.FindLink(_game).Status);
    }

    [Fact]
    public void 混淆的日志里有链接_Found()
    {
        WriteLog(GameLogSamples.Obfuscate(Utf8WithBom(GameLogSamples.JsonLine(GameLogSamples.Link()))));

        var result = _reader.FindLink(_game);

        Assert.Equal(GachaLinkStatus.Found, result.Status);
        Assert.Equal("rec0001", result.Link?.RecordId);
    }

    [Fact]
    public void 明文日志里有链接_也能找到()
    {
        WriteLog(Utf8WithBom(GameLogSamples.UrlLine(GameLogSamples.Link())));

        Assert.Equal(GachaLinkStatus.Found, _reader.FindLink(_game).Status);
    }

    [Fact]
    public void 日志里没有链接_LinkNotFound()
    {
        WriteLog(GameLogSamples.Obfuscate(Utf8WithBom("Log file open, [2026.11.17-03.29.25]\r\n")));

        Assert.Equal(GachaLinkStatus.LinkNotFound, _reader.FindLink(_game).Status);
    }

    [Fact]
    public void 游戏正在写日志时_也能读()
    {
        WriteLog(GameLogSamples.Obfuscate(Utf8WithBom(GameLogSamples.JsonLine(GameLogSamples.Link()))));
        using var writer = new FileStream(
            GachaLogReader.ClientLogPath(_game), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);

        Assert.Equal(GachaLinkStatus.Found, _reader.FindLink(_game).Status);
    }

    [Fact]
    public void 日志被关闭_LoggingDisabled_即使旧日志里有链接()
    {
        WriteLog(GameLogSamples.Obfuscate(Utf8WithBom(GameLogSamples.JsonLine(GameLogSamples.Link()))));
        WriteIni(Encoding.UTF8.GetBytes("[Core.Log]\r\nGlobal=off\r\n"));

        Assert.True(_reader.IsLoggingDisabled(_game));
        Assert.Equal(GachaLinkStatus.LoggingDisabled, _reader.FindLink(_game).Status);
    }

    [Fact]
    public void 没有EngineIni_日志开着_打开日志什么都不做()
    {
        Assert.False(_reader.IsLoggingDisabled(_game));
        Assert.Null(_reader.EnableLogging(_game));
    }

    [Fact]
    public void 打开日志_先备份原文件再删掉那一行()
    {
        var original = Encoding.UTF8.GetBytes("[Core.Log]\r\nGlobal=off\r\nLogTemp=Log\r\n");
        WriteIni(original);

        var backup = _reader.EnableLogging(_game);

        Assert.Equal(GachaLogReader.EngineIniPath(_game) + ".xiyin-20261117-150809.bak", backup);
        Assert.Equal(original, File.ReadAllBytes(backup!));
        Assert.Equal("[Core.Log]\r\nLogTemp=Log\r\n", File.ReadAllText(GachaLogReader.EngineIniPath(_game)));
        Assert.False(_reader.IsLoggingDisabled(_game));
    }

    [Fact]
    public void 日志开着_不改文件也不备份()
    {
        WriteIni(Encoding.UTF8.GetBytes("[Core.Log]\r\nGlobal=Log\r\n"));

        Assert.Null(_reader.EnableLogging(_game));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(GachaLogReader.EngineIniPath(_game))!));
    }

    [Fact]
    public void UTF16文件_写回后编码和BOM不变()
    {
        var utf16 = new UnicodeEncoding(bigEndian: false, byteOrderMark: true);
        WriteIni([.. utf16.GetPreamble(), .. utf16.GetBytes("[Core.Log]\r\nGlobal=None\r\n[Audio]\r\nVolume=1\r\n")]);

        _reader.EnableLogging(_game);

        byte[] expected = [.. utf16.GetPreamble(), .. utf16.GetBytes("[Core.Log]\r\n[Audio]\r\nVolume=1\r\n")];
        Assert.Equal(expected, File.ReadAllBytes(GachaLogReader.EngineIniPath(_game)));
    }

    private static byte[] Utf8WithBom(string text) => [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(text)];

    private void WriteLog(byte[] bytes) => Write(GachaLogReader.ClientLogPath(_game), bytes);

    private void WriteIni(byte[] bytes) => Write(GachaLogReader.EngineIniPath(_game), bytes);

    private static void Write(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }
}