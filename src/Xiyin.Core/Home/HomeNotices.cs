using Xiyin.Core.Community;
using Xiyin.Core.Game;
using Xiyin.Core.Logging;
using Xiyin.Core.Todo;

namespace Xiyin.Core.Home;

// 点击提示后去哪里
public enum HomeNoticeTarget
{
    AccountInfo,

    TodoList,

    Gacha,
}

public sealed record HomeNotice(Notice Notice, HomeNoticeTarget Target);

public interface IHomeNotices
{
    // 进入主页时
    HomeNotice? OnEnter();

    // 停在主页时数据刷新了
    HomeNotice? OnRefreshed();
}

// 主页一次只弹一条提示：自动签到失败优先，没有时再看待办，待办留到下次进入主页
public sealed class HomeNotices(ISignSettings signSettings, ITodoService todos) : IHomeNotices
{
    // 这次进入主页已经弹过签到失败提示
    private bool _signShown;

    public HomeNotice? OnEnter()
    {
        var sign = Try(TakeSignReport);
        _signShown = sign is not null;
        return sign ?? Try(todos.Check);
    }

    public HomeNotice? OnRefreshed() => _signShown ? null : Try(todos.Check);

    // 有没看过的签到失败报告时提示一次，然后标记为已看
    private HomeNotice? TakeSignReport()
    {
        if (signSettings.GetReport() is not { } report || SignMessages.HomeNotice(report) is not { } notice)
        {
            return null;
        }

        signSettings.SetReport(report with { Seen = true });
        return new HomeNotice(notice, HomeNoticeTarget.AccountInfo);
    }

    private static HomeNotice? Try(Func<HomeNotice?> check)
    {
        try
        {
            return check();
        }
        catch (Exception e)
        {
            Log.Warning("主页", "检查提示时出错", e);
            return null;
        }
    }
}
