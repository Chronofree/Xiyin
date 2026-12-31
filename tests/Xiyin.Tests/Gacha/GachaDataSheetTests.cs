using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaDataSheetTests
{
    private const int TimeColumn = 0;
    private const int SourceColumn = 6;
    private const int PlayerColumn = 7;
    private const int IdColumn = 10;

    private static readonly IReadOnlyList<GachaRecord> Records = GachaRecordIds.Assign("100000001", 1,
    [
        GachaSamples.Item("2026-11-12 11:16:45", "维里奈", "1503", "角色", 5),
        GachaSamples.Item("2026-11-12 11:16:30", "源能臂铠·测肆"),
    ]);

    [Fact]
    public void 不改直接读_和原来一样()
    {
        var player = Assert.Single(GachaDataSheet.Parse(Exported()).Players);

        Assert.Equal("100000001", player.PlayerId);
        Assert.Equal(Records, player.Records);
    }

    // 46338.46… 是表格软件把 2026-11-12 11:16:30 存成日期后的样子
    [Theory]
    [InlineData("2026/11/12 11:16")]
    [InlineData("46338.46979166667")]
    public void 时间被表格软件改过_按记录编号还原(string time)
    {
        var parsed = GachaDataSheet.Parse(Edit(rows => rows[1][TimeColumn] = time));

        Assert.True(parsed.Succeeded, parsed.Detail);
        Assert.Equal(Records, parsed.Players[0].Records);
    }

    [Fact]
    public void 排过序_删掉几行_也能读()
    {
        var parsed = GachaDataSheet.Parse(Edit(rows => rows.RemoveAt(1)));

        Assert.Equal("维里奈", Assert.Single(parsed.Players[0].Records).Name);
    }

    [Theory]
    [InlineData(TimeColumn, "2025-11-12 11:16:30", "时间和记录编号对不上")]
    [InlineData(IdColumn, "", "手动补全请用")]
    [InlineData(IdColumn, "123", "不正确")]
    [InlineData(SourceColumn, "手动", "不正确")]
    [InlineData(SourceColumn, "不知道", "来源应为")]
    public void 改错了_整个文件不导入_写明行号(int column, string value, string reason)
    {
        var parsed = GachaDataSheet.Parse(Edit(rows => rows[1][column] = value));

        Assert.False(parsed.Succeeded);
        Assert.Empty(parsed.Players);
        Assert.StartsWith("第 2 行：", parsed.Detail);
        Assert.Contains(reason, parsed.Detail);
    }

    [Fact]
    public void 删了UID一列_还是数据表格_写明缺少的列()
    {
        var bytes = Edit(rows => rows.ForEach(r => r.RemoveAt(PlayerColumn)));

        Assert.Equal(GachaFileKind.Data, GachaFileIdentifier.Identify(bytes).Kind);
        Assert.Equal("缺少列名：UID", GachaDataSheet.Parse(bytes).Detail);
    }

    private static byte[] Exported() => GachaWorkbook.WriteRecords(Records, GachaCatalogProvider.LoadBuiltIn());

    // 改几个单元格后重新写成表格
    private static byte[] Edit(Action<List<List<string>>> edit)
    {
        var rows = XlsxReader.Read(Exported())!.Select(r => r.Fields.ToList()).ToList();
        edit(rows);

        return TestWorkbook.Write(rows);
    }
}
