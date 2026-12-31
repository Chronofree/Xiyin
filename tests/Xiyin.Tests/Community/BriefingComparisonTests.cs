using Xiyin.Core.Community;

namespace Xiyin.Tests.Community;

public sealed class BriefingComparisonTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 20, 0, 0, TimeSpan.FromHours(8));

    // closed：几小时前结束；为 null 时还在进行中
    private static BriefingRecord Record(int index, double? closed = 24, BriefingKind kind = BriefingKind.Version) =>
        new(kind, index, "标题", Now, closed is { } hours ? Now.AddHours(-hours) : null, "{}");

    private static BriefingResource Resource(long total, string increase = "") =>
        new(2, total, increase, Array.Empty<BriefingSource>());

    [Theory]
    [InlineData(BriefingKind.Version, 30700, 30800, true)]
    [InlineData(BriefingKind.Version, 30800, 40000, true)]
    [InlineData(BriefingKind.Version, 30600, 30800, false)]
    [InlineData(BriefingKind.Version, 30800, 40100, false)]
    [InlineData(BriefingKind.Version, 30800, 30700, false)]
    [InlineData(BriefingKind.Month, 202611, 202612, true)]
    [InlineData(BriefingKind.Month, 202612, 202701, true)]
    [InlineData(BriefingKind.Month, 202611, 202701, false)]
    [InlineData(BriefingKind.Week, 202646, 202647, true)]
    [InlineData(BriefingKind.Week, 202652, 202701, true)]
    [InlineData(BriefingKind.Week, 202653, 202701, true)]
    [InlineData(BriefingKind.Week, 202645, 202647, false)]
    public void 是不是紧挨着的下一期(BriefingKind kind, int previous, int current, bool expected)
    {
        Assert.Equal(expected, BriefingComparison.IsNext(kind, previous, current));
    }

    [Fact]
    public void 上一期_找紧挨着的()
    {
        var records = new[] { Record(40000, closed: null), Record(30800), Record(30700) };

        Assert.Equal(30800, BriefingComparison.Previous(records, records[0])?.Index);
        Assert.Equal(30700, BriefingComparison.Previous(records, records[1])?.Index);
        Assert.Null(BriefingComparison.Previous(records, records[2]));
    }

    [Fact]
    public void 上一期_中间缺了或不是最终结果时没有()
    {
        Assert.Null(BriefingComparison.Previous(new[] { Record(30600) }, Record(30800)));
        Assert.Null(BriefingComparison.Previous(new[] { Record(30700, closed: 1) }, Record(30800)));
        Assert.Null(BriefingComparison.Previous(new[] { Record(30700, closed: null) }, Record(30800)));
    }

    [Fact]
    public void 已结束_优先用官方的百分比()
    {
        Assert.Equal("比上期 +119.7%", BriefingComparison.Text(Record(30700), Resource(18963, "119.7%"), 100));
        Assert.Equal("比上期 +119.7%", BriefingComparison.Text(Record(30700), Resource(18963, "119.7%"), null));
    }

    [Theory]
    [InlineData(8282, 18963, "比上期 -56.3%")]
    [InlineData(19, 30, "比上期 -36.7%")]
    [InlineData(30, 19, "比上期 +57.9%")]
    [InlineData(20, 10, "比上期 +100%")]
    [InlineData(10, 10, "和上期相同")]
    [InlineData(0, 0, "和上期相同")]
    [InlineData(5, 0, "上期 0")]
    [InlineData(0, 5, "比上期 -100%")]
    public void 已结束_官方没给时自己算(long total, long previous, string expected)
    {
        Assert.Equal(expected, BriefingComparison.Text(Record(30800), Resource(total), previous));
    }

    [Fact]
    public void 进行中_只写上期的数()
    {
        Assert.Equal("上期 8,282", BriefingComparison.Text(Record(40000, closed: null), Resource(1200), 8282));
    }

    [Fact]
    public void 没有上一期()
    {
        Assert.Equal("没有上期数据", BriefingComparison.Text(Record(30800), Resource(8282), null));
        Assert.Equal("没有上期数据", BriefingComparison.Text(Record(40000, closed: null), Resource(1200), null));
    }
}
