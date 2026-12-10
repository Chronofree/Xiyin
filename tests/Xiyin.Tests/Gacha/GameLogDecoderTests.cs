using System.Text;
using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GameLogDecoderTests
{
    [Fact]
    public void 真实日志开头三个字节_解出UTF8的BOM()
    {
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, GameLogDecoder.Decode([0x00, 0x54, 0x50]));
    }

    [Fact]
    public void 每个字节混淆后都能还原()
    {
        var all = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();

        Assert.Equal(all, GameLogDecoder.Decode(GameLogSamples.Obfuscate(all)));
    }

    [Fact]
    public void 混淆的日志行_还原成明文()
    {
        const string line = "Log file open, [2026.11.17-03.29.25]\r\n";
        var obfuscated = GameLogSamples.Obfuscate(Encoding.UTF8.GetBytes(line));

        Assert.Equal(line, Encoding.UTF8.GetString(GameLogDecoder.Decode(obfuscated)));
    }

    [Fact]
    public void 空数据_返回空()
    {
        Assert.Empty(GameLogDecoder.Decode([]));
    }
}