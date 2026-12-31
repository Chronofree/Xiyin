using Xiyin.Core.Activity;
using Xiyin.Core.Todo;

namespace Xiyin.Tests.Activity;

public sealed class ActivityTodoSourceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 21, 0, 0, TimeSpan.FromHours(8));

    [Fact]
    public void 进行中的列出_7天内开始的单独一组_深塔不重复()
    {
        var items = Items(Now);

        var running = Assert.Single(items, i => i.Section == TodoSection.Task);
        Assert.Equal("旷野赠礼", running.Name);
        Assert.True(running is { IsSoon: false, CanMarkDone: true });

        var upcoming = Assert.Single(items, i => i.Section == TodoSection.Upcoming);
        Assert.Equal("昔影寻踪", upcoming.Name);
        Assert.False(upcoming.CanMarkDone);
    }

    [Fact]
    public void 剩不到3天_快到期()
    {
        var item = Assert.Single(Items(new DateTimeOffset(2027, 1, 12, 0, 0, 0, TimeSpan.FromHours(8))), i => i is { Section: TodoSection.Task, IsSoon: true });

        Assert.Equal("昔影寻踪", item.Name);
        Assert.True(item.CanRemind);
    }

    [Fact]
    public void 卡池_截止时间相同的合成一行()
    {
        var banner = Assert.Single(Items(Now), i => i.Section == TodoSection.Banner);

        Assert.Equal("角色活动唤取、武器活动唤取", banner.Name);
        Assert.Equal("沉溺猩红夜色、飞星自春天启航、魇欲", banner.Detail);
    }

    [Fact]
    public void 还没获取过_没有内容() => Assert.Empty(new ActivityTodoSource(new FixedActivities(null)).GetItems(Now));

    private static IReadOnlyList<TodoItem> Items(DateTimeOffset now) =>
        new ActivityTodoSource(new FixedActivities(ActivityParser.Parse(ActivitySamples.Page, now))).GetItems(now);

    private sealed class FixedActivities(ActivityData? data) : IActivityService
    {
        public ActivityData? Get() => data;

        public Task<bool> RefreshIfStaleAsync() => Task.FromResult(false);
    }
}
