using Xiyin.Core.Community;
using Xiyin.Core.Todo;

namespace Xiyin.Tests.Community;

public sealed class WeeklyTodoSourceTests
{
    private static readonly TimeSpan Cn = TimeSpan.FromHours(8);

    // 2027-01-04 是周一
    private static readonly DateTimeOffset Reset = new(2027, 1, 4, 4, 0, 0, Cn);
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 21, 0, 0, Cn);

    private static DailyData Daily(int weekly, int rouge, int frame, DateTimeOffset? reset = null) => new(
        Now, null, null, null, null, null,
        new DailyItem("战歌重奏", weekly, 3, reset),
        new DailyItem("千道门扉的异想", rouge, 6000, reset),
        new DailyItem("", frame, 2000, reset),
        null, null, null);

    [Fact]
    public void 没做完的列出_做完的不列出_没有重置时间按周一4点()
    {
        var items = WeeklyTodoSource.Due(Daily(1, 6000, 800), Now, canRemind: true, Now);

        Assert.Equal("战歌重奏 1/3,周度游历 800/2000", string.Join(',', items.Select(i => $"{i.Name} {i.Progress}")));
        Assert.All(items, i => Assert.Equal(Reset, i.EndAt));
        Assert.All(items, i => Assert.True(i is { Kind: TodoKind.Weekly, IsSoon: true, Resets: true }));
        Assert.Equal(0.4, items[1].Ratio);
    }

    [Fact]
    public void 剩余超过2天_不列出()
    {
        var friday = new DateTimeOffset(2027, 1, 1, 12, 0, 0, Cn);

        Assert.Empty(WeeklyTodoSource.Due(Daily(1, 0, 0), friday, canRemind: true, friday));
    }

    [Fact]
    public void 重置后还没刷新_上周的数据不列出()
    {
        Assert.Empty(WeeklyTodoSource.Due(Daily(1, 0, 0), Reset.AddHours(-1), canRemind: false, Reset.AddHours(1)));
    }

    [Fact]
    public void 官方给了重置时间_用官方的()
    {
        var reset = Now.AddHours(10);

        Assert.All(WeeklyTodoSource.Due(Daily(1, 0, 0, reset), Now, canRemind: true, Now), i => Assert.Equal(reset, i.EndAt));
    }

    [Fact]
    public void 重置时间()
    {
        Assert.Equal(Reset, WeeklyTodoSource.NextReset(Reset.AddSeconds(-1)));
        Assert.Equal(Reset.AddDays(7), WeeklyTodoSource.NextReset(Reset));

        // UTC 周日 19:00 是北京时间周一 03:00
        Assert.Equal(Reset, WeeklyTodoSource.NextReset(new DateTimeOffset(2027, 1, 3, 19, 0, 0, TimeSpan.Zero)));
    }
}
