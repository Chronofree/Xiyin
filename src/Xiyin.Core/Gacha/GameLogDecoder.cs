namespace Xiyin.Core.Gacha;

// Client.log 解混淆：字节最低位为 1 时异或 0xA5，否则异或 0xEF
public static class GameLogDecoder
{
    public static byte[] Decode(ReadOnlySpan<byte> data)
    {
        var result = new byte[data.Length];
        for (var i = 0; i < data.Length; i++)
        {
            var b = data[i];
            result[i] = (byte)(b ^ ((b & 1) != 0 ? 0xA5 : 0xEF));
        }

        return result;
    }
}