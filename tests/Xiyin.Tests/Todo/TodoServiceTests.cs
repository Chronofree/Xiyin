using Xiyin.Core.Game;
using Xiyin.Core.Home;
using Xiyin.Core.Redeem;
using Xiyin.Core.Storage;
using Xiyin.Core.Todo;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Todo;

public sealed class TodoServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.FromHours(8));

    private readonly InMemorySettingStore _settings = new();
    private readonly FakeRedeemService _redeem = new();

    [Fact]
    public void 一个来源出错_其他的照常()
    {
        var service = Service(new BrokenSource(), new FixedSource(Item("a", hours: 5)));

        Assert.Equal("a", Assert.Single(service.GetList().Tasks).Key);
        Assert.NotNull(service.Check());
    }

    [Fact]
    public void 列表分组_按时间排_过期的去掉()
    {
        var list = Service(
            new FixedSource(Record("记录"), Item("后", hours: 90) with { IsSoon = false }, Item("卡池", hours: 9) with { Section = TodoSection.Banner }),
            new FixedSource(Item("过期", hours: 0), Item("先", hours: 5), Item("将来", hours: 99) with { Section = TodoSection.Upcoming, StartAt = Now.AddHours(9) })).GetList();

        Assert.Equal("先,后", Keys(list.Tasks));
        Assert.Equal("记录", Keys(list.Records));
        Assert.Equal("将来", Keys(list.Upcoming));
        Assert.Equal("卡池", Keys(list.Banners));
        Assert.Equal(1, list.SoonCount);
        Assert.Equal(3, list.OpenCount);
        Assert.False(list.IsEmpty);
        Assert.True(Service().GetList().IsEmpty);
    }

    [Fact]
    public void 提示_只写两个名称_数量和列表一致_抽卡记录另起一行()
    {
        var service = Service(new FixedSource(
            Item("a", hours: 30) with { Name = "战歌重奏", Progress = "1/3" },
            Item("b", hours: 5) with { Name = "昔影寻踪" },
            Item("c", hours: 40),
            Item("还早", hours: 90) with { IsSoon = false },
            Record("记录")));

        var notice = service.Check()!;

        Assert.Equal(NoticeKind.Warning, notice.Notice.Kind);
        Assert.Equal("3 项快到期", notice.Notice.Title);
        Assert.Equal("昔影寻踪、战歌重奏 1/3 等 3 项\n名称记录", notice.Notice.Text);
        Assert.Equal(HomeNoticeTarget.TodoList, notice.Target);
        Assert.Null(service.Check());
    }

    [Fact]
    public void 有新的才提示_新的写在前面_数量算全部()
    {
        Assert.NotNull(Service(new FixedSource(Item("a", hours: 5))).Check());

        var notice = Service(new FixedSource(Item("a", hours: 5), Item("b", hours: 6))).Check()!;

        Assert.Equal("2 项快到期", notice.Notice.Title);
        Assert.Equal("名称b、名称a", notice.Notice.Text);
        Assert.NotNull(Service(new FixedSource(Item("a", hours: 40))).Check());
    }

    [Fact]
    public void 只有抽卡记录_单独提示_跳到抽卡页()
    {
        var service = Service(new FixedSource(Record("记录:1")));

        var notice = service.Check()!;

        Assert.Equal("名称记录:1", notice.Notice.Title);
        Assert.Equal("说明", notice.Notice.Text);
        Assert.Equal(HomeNoticeTarget.Gacha, notice.Target);
        Assert.Null(service.Check());
        Assert.NotNull(Service(new FixedSource(Record("记录:2"))).Check());
    }

    [Fact]
    public void 数据不够新_列出但不提示()
    {
        var service = Service(new FixedSource(Item("a", hours: 5) with { CanRemind = false }));

        Assert.Equal(1, service.GetList().SoonCount);
        Assert.Null(service.Check());
    }

    [Fact]
    public void 设置里关掉的种类_不提示也不算快到期_列表照常()
    {
        var todoSettings = new TodoSettings(_settings);
        todoSettings.SetRemind(TodoKind.Activity, false);
        var service = Service(new FixedSource(Item("a", hours: 5)));

        Assert.Null(service.Check());
        Assert.Equal(0, service.GetList().SoonCount);
        Assert.Single(service.GetList().Tasks);
        Assert.True(todoSettings.GetRemind(TodoKind.Tower));

        todoSettings.SetRemind(TodoKind.Activity, true);
        Assert.NotNull(service.Check());
    }

    [Fact]
    public void 标记完成后移到已完成_不提醒_可以取消()
    {
        var item = Item("a", hours: 5);
        var service = Service(new FixedSource(item));

        service.SetDone(item, done: true);
        Assert.Empty(service.GetList().Tasks);
        Assert.Equal("a", Keys(service.GetList().Done));
        Assert.Null(service.Check());

        service.SetDone(item, done: false);
        Assert.Single(service.GetList().Tasks);
        Assert.Empty(service.GetList().Done);
        Assert.NotNull(service.Check());
    }

    [Fact]
    public void 写入时清理过期和坏的记录()
    {
        var kept = Now.AddDays(1).ToUnixTimeSeconds();
        _settings.Set(SettingKeys.TodoReminded, $"旧的:{Now.AddDays(-1).ToUnixTimeSeconds()},坏的,留下:{kept}");

        Service(new FixedSource(Item("a", hours: 5))).Check();

        Assert.Equal($"留下:{kept},a:{Now.AddHours(5).ToUnixTimeSeconds()}", _settings.Get(SettingKeys.TodoReminded));
    }

    [Fact]
    public void 兑换码_单独时写个数_和快到期的一起时算1项()
    {
        _redeem.List = Codes(false, false, true);
        var alone = Service();
        Assert.Equal("2 个兑换码", TodoText.Entry(alone.GetList()));
        Assert.False(alone.GetList().IsEmpty);
        Assert.Null(alone.Check());

        var both = Service(new FixedSource(Item("a", hours: 5)));
        Assert.Equal("2 项快到期", TodoText.Entry(both.GetList()));
        var notice = both.Check()!;
        Assert.Equal("2 项快到期", notice.Notice.Title);
        Assert.Equal("名称a、前瞻兑换码", notice.Notice.Text);

        var more = Service(new FixedSource(Item("b", hours: 5), Item("c", hours: 6)));
        Assert.Equal("名称b、名称c 等 3 项", more.Check()!.Notice.Text);
    }

    [Fact]
    public void 兑换码_全部标记后不算_读取出错不影响待办()
    {
        var service = Service(new FixedSource(Item("a", hours: 5)));
        _redeem.List = Codes(true, true);
        Assert.Equal("1 项快到期", TodoText.Entry(service.GetList()));
        Assert.Equal("0", TodoText.Entry(Service().GetList()));

        _redeem.Fails = true;
        Assert.Null(service.GetList().Redeem);
        Assert.Equal("1 项快到期", service.Check()?.Notice.Title);
    }

    [Fact]
    public void 兑换码的时间文字_推算的写约()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("UTC+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8");
        var list = Codes(false);

        Assert.Equal("剩余 26 小时", TodoText.RedeemTime(list, Now));
        Assert.Equal("12月31日 周四 14:00 截止", TodoText.RedeemTip(list, zone));
        Assert.Equal("剩余约 26 小时", TodoText.RedeemTime(list with { IsEstimated = true }, Now));
        Assert.Equal("12月31日 周四 14:00 前后截止", TodoText.RedeemTip(list with { IsEstimated = true }, zone));
    }

    [Fact]
    public void 时间文字()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("UTC+8", TimeSpan.FromHours(8), "UTC+8", "UTC+8");
        var upcoming = Item("a", hours: 99) with { Section = TodoSection.Upcoming, StartAt = Now.AddHours(16) };

        Assert.Equal("剩余 31 小时", TodoText.Time(Item("a", hours: 31), Now));
        Assert.Equal("16 小时后开始", TodoText.Time(upcoming, Now));
        Assert.Equal("2 天后开始", TodoText.Time(upcoming with { StartAt = Now.AddHours(50) }, Now));
        Assert.Equal("12月31日 周四 04:00 开始", TodoText.Tip(upcoming, zone));
        Assert.Equal("12月31日 周四 04:00 重置\n说明", TodoText.Tip(Item("a", hours: 16) with { Resets = true, Detail = "说明" }, zone));
        Assert.Equal("说明", TodoText.Tip(Record("记录"), zone));
    }

    private TodoService Service(params ITodoSource[] sources) =>
        new(sources, _redeem, new TodoSettings(_settings), _settings, new ManualTimeProvider(Now));

    private static RedeemList Codes(params bool[] used) =>
        new(used.Select((u, i) => new RedeemItem($"TESTCODE{i}", u)).ToList(), Now.AddHours(26), IsOfficial: true, IsEstimated: false);

    private static string Keys(IEnumerable<TodoItem> items) => string.Join(',', items.Select(i => i.Key));

    private static TodoItem Item(string key, int hours) =>
        new(TodoKind.Activity, key, $"名称{key}", Now.AddHours(hours)) { IsSoon = true, CanRemind = true };

    private static TodoItem Record(string key) =>
        new(TodoKind.GachaRecord, key, $"名称{key}", null) { IsSoon = true, CanRemind = true, Detail = "说明" };

    private sealed class FixedSource(params TodoItem[] items) : ITodoSource
    {
        public IReadOnlyList<TodoItem> GetItems(DateTimeOffset now) => items;
    }

    private sealed class BrokenSource : ITodoSource
    {
        public IReadOnlyList<TodoItem> GetItems(DateTimeOffset now) => throw new InvalidOperationException("坏了");
    }
}
