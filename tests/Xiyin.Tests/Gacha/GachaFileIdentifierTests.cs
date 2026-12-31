using System.Text;
using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaFileIdentifierTests
{
    [Theory]
    [InlineData("", "已损坏")]
    [InlineData("随便写的文字", "已损坏")]
    [InlineData("[1, 2]", "没有鸣潮的抽卡记录")]
    [InlineData("{\"name\":\"别的软件\"}", "没有鸣潮的抽卡记录")]
    [InlineData("{\"wuwa\":[{\"uid\":\"100000001\",\"list\":[]}]}", "没有抽卡记录")]
    public void 无关的文字文件(string text, string reason) =>
        AssertUnknown(Encoding.UTF8.GetBytes(text), reason);

    [Theory]
    [InlineData(new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x14, 0x00 }, "已损坏")]
    [InlineData(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1 }, "另存为不加密的 xlsx")]
    public void 打不开的表格(byte[] bytes, string reason) => AssertUnknown(bytes, reason);

    // 有一两个列名碰巧相同也不算
    [Theory]
    [InlineData("日期,金额")]
    [InlineData("时间,名称,数量")]
    [InlineData("UID,时间,名称")]
    [InlineData("# 只有说明")]
    [InlineData("")]
    public void 无关的表格(string header) =>
        AssertUnknown(TestWorkbook.Write([header.Split(','), ["1", "2", "3"]]), "没有“时间、卡池、名称、星级”这些列名");

    [Fact]
    public void 空表格() => AssertUnknown(TestWorkbook.Write([]), "没有“时间、卡池、名称、星级”这些列名");

    [Theory]
    [InlineData("时间,卡池,名称,星级", GachaFileKind.Completion)]
    [InlineData("时间,卡池,名称", GachaFileKind.Completion)]
    [InlineData("时间,卡池,名称,星级,UID,记录编号", GachaFileKind.Data)]
    public void 有列名的表格(string header, GachaFileKind kind) =>
        Assert.Equal(kind, GachaFileIdentifier.Identify(TestWorkbook.Write([header.Split(',')])).Kind);

    // 内容有错的数据文件交给导入，由它写明第几条
    [Fact]
    public void 内容有错的数据文件_还是数据文件() =>
        Assert.Equal(GachaFileKind.Data, GachaFileIdentifier.Identify("{\"wuwa\":[{\"uid\":\"100000001\"}]}"u8.ToArray()).Kind);

    private static void AssertUnknown(byte[] bytes, string reason)
    {
        var check = GachaFileIdentifier.Identify(bytes);

        Assert.Equal(GachaFileKind.Unknown, check.Kind);
        Assert.Contains(reason, check.Reason);
    }
}
