using System.Text;

namespace Xiyin.Core.Gacha;

public enum GachaFileKind
{
    // 导出的数据文件：JSON 或数据表格
    Data,

    // 补全用的表格
    Completion,

    // 两种都不是，或者内容已损坏
    Unknown,

    Unreadable,
}

// Reason：不能导入的原因
public sealed record GachaFileCheck(GachaFileKind Kind, string Reason = "");

// 导入前先判断选的是什么文件。只看内容，不看文件名和扩展名；具体哪一行不对由各自的流程说明
public static class GachaFileIdentifier
{
    public static GachaFileCheck Identify(byte[] bytes)
    {
        if (GachaSheetReader.IsOldFormat(bytes))
        {
            return Unknown(GachaSheetReader.OldFormat);
        }

        return IsWorkbook(bytes) ? IdentifyWorkbook(bytes) : IdentifyJson(bytes);
    }

    // xlsx 是 zip 文件
    internal static bool IsWorkbook(byte[] bytes) => bytes is [(byte)'P', (byte)'K', ..];

    private static GachaFileCheck IdentifyWorkbook(byte[] bytes)
    {
        if (XlsxReader.Read(bytes) is not { } rows)
        {
            return Unknown(GachaSheetReader.Damaged);
        }

        if (GachaDataSheet.HasHeader(rows))
        {
            return new GachaFileCheck(GachaFileKind.Data);
        }

        return GachaSheetReader.HasHeader(rows)
            ? new GachaFileCheck(GachaFileKind.Completion)
            : Unknown("第一个工作表里没有“时间、卡池、名称、星级”这些列名");
    }

    private static GachaFileCheck IdentifyJson(byte[] bytes)
    {
        var parsed = GachaExchange.Parse(Encoding.UTF8.GetString(bytes));
        return parsed.Error switch
        {
            GachaExchangeError.InvalidJson => Unknown("文件已损坏，或者不是 JSON、xlsx 格式"),
            GachaExchangeError.NoWuwaSection => Unknown("文件中没有鸣潮的抽卡记录"),
            _ when parsed.Succeeded && parsed.Players.All(p => p.Records.Count == 0) => Unknown("文件中没有抽卡记录"),
            _ => new GachaFileCheck(GachaFileKind.Data),
        };
    }

    private static GachaFileCheck Unknown(string reason) => new(GachaFileKind.Unknown, reason);
}
