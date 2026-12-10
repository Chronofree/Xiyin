using Xiyin.Core.Gacha;

namespace Xiyin.Tests.Gacha;

public sealed class GachaRecordIdsTests
{
    [Fact]
    public void ID格式_Unix秒加卡池类型加序号()
    {
        var record = Assert.Single(GachaRecordIds.Assign("p1", 1, [GachaSamples.Item("2026-11-12 11:16:30")]));

        Assert.Equal("17944533900101", record.Id);
        Assert.Equal("p1", record.PlayerId);
        Assert.Equal(1, record.PoolType);
    }

    [Fact]
    public void 卡池类型两位数_补零()
    {
        var record = Assert.Single(GachaRecordIds.Assign("p1", 12, [GachaSamples.Item("2026-11-12 11:16:30")]));

        Assert.Equal("17944533901201", record.Id);
    }

    [Fact]
    public void 结果从旧到新排列()
    {
        var records = GachaRecordIds.Assign("p1", 1,
        [
            GachaSamples.Item("2026-11-12 11:16:30"),
            GachaSamples.Item("2026-11-12 11:16:22"),
        ]);

        Assert.Equal(new[] { "17944533820101", "17944533900101" }, records.Select(r => r.Id));
    }

    [Fact]
    public void 十连_按抽取先后从01编到10()
    {
        var pull = GachaSamples.TenPull("2026-11-12 11:16:30");

        var records = GachaRecordIds.Assign("p1", 1, pull);

        Assert.Equal(Enumerable.Range(1, 10).Select(i => $"179445339001{i:D2}"), records.Select(r => r.Id));
        Assert.Equal("物品01", records[0].Name);
        Assert.Equal("物品10", records[9].Name);
    }

    [Fact]
    public void 前面多了新记录_已有记录的ID不变()
    {
        var before = GachaSamples.TenPull("2026-11-12 11:16:30").Append(GachaSamples.Item("2026-11-12 11:16:22")).ToList();
        var after = new[] { GachaSamples.Item("2026-11-17 02:04:43") }.Concat(before).ToList();

        var oldIds = GachaRecordIds.Assign("p1", 1, before).Select(r => r.Id);
        var newIds = GachaRecordIds.Assign("p1", 1, after).Select(r => r.Id);

        Assert.Equal(oldIds, newIds.Take(11));
        Assert.Equal(12, newIds.Distinct().Count());
    }

    [Fact]
    public void 最早的记录过了6个月不再返回_其余记录的ID不变()
    {
        var full = GachaSamples.TenPull("2026-11-12 11:16:30").Append(GachaSamples.Item("2026-05-17 22:57:19")).ToList();
        var trimmed = full.Take(10).ToList();

        var fullIds = GachaRecordIds.Assign("p1", 1, full).Select(r => r.Id).Skip(1);
        var trimmedIds = GachaRecordIds.Assign("p1", 1, trimmed).Select(r => r.Id);

        Assert.Equal(fullIds, trimmedIds);
    }

    [Fact]
    public void 同一秒不同卡池_各自从01编号()
    {
        var item = GachaSamples.Item("2026-11-12 11:16:30");

        Assert.Equal("17944533900101", GachaRecordIds.Assign("p1", 1, [item])[0].Id);
        Assert.Equal("17944533900201", GachaRecordIds.Assign("p1", 2, [item])[0].Id);
    }

    [Fact]
    public void 没有记录_返回空()
    {
        Assert.Empty(GachaRecordIds.Assign("p1", 1, []));
    }

    [Fact]
    public void 按规则生成的ID_都能通过检查()
    {
        var records = GachaRecordIds.Assign("p1", 12, GachaSamples.TenPull("2026-11-12 11:16:30"));

        Assert.All(records, r => Assert.True(GachaRecordIds.Matches(r)));
    }

    [Theory]
    [InlineData("17944533900201")]
    [InlineData("17944533910101")]
    [InlineData("17944533900100")]
    [InlineData("1794453390010")]
    [InlineData("1794453390010a")]
    public void ID与时间或卡池类型对不上_检查不通过(string id)
    {
        var record = Assert.Single(GachaRecordIds.Assign("p1", 1, [GachaSamples.Item("2026-11-12 11:16:30")])) with { Id = id };

        Assert.False(GachaRecordIds.Matches(record));
    }
}