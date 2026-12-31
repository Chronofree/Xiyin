using Xiyin.Core.Community;
using Xiyin.Core.Game;
using Xiyin.Core.Home;
using Xiyin.Core.Todo;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Home;

public sealed class HomeNoticesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.FromHours(8));

    private readonly SignSettings _sign = new(new InMemorySettingStore());
    private readonly FakeTodos _todos = new();
    private readonly HomeNotices _notices;

    public HomeNoticesTests() => _notices = new HomeNotices(_sign, _todos);

    [Fact]
    public void 签到失败优先_待办留到下次进入()
    {
        _sign.SetReport(new SignReport(Now, [new SignFailure("甲", false, "网络错误")], Seen: false));

        var notice = _notices.OnEnter();

        Assert.NotNull(notice);
        Assert.NotEqual(FakeTodos.Title, notice.Notice.Title);
        Assert.Equal(HomeNoticeTarget.AccountInfo, notice.Target);
        Assert.Null(_notices.OnRefreshed());
        Assert.Equal(0, _todos.Checks);

        Assert.True(_sign.GetReport()?.Seen);
        Assert.Equal(FakeTodos.Title, _notices.OnEnter()?.Notice.Title);
    }

    [Fact]
    public void 没有签到失败_进入和刷新都看待办()
    {
        Assert.Equal(FakeTodos.Title, _notices.OnEnter()?.Notice.Title);
        Assert.Equal(FakeTodos.Title, _notices.OnRefreshed()?.Notice.Title);
    }

    [Fact]
    public void 待办出错_不影响主页()
    {
        _todos.Fails = true;

        Assert.Null(_notices.OnEnter());
    }

    private sealed class FakeTodos : ITodoService
    {
        public const string Title = "待办提示";

        public int Checks { get; private set; }

        public bool Fails { get; set; }

        public TodoList GetList() => new([], [], [], [], []);

        public HomeNotice? Check()
        {
            Checks++;
            return Fails ? throw new InvalidOperationException("坏了") : new HomeNotice(new Notice(NoticeKind.Warning, Title, ""), HomeNoticeTarget.TodoList);
        }

        public void SetDone(TodoItem item, bool done)
        {
        }
    }
}
