using Xiyin.Core.Game;

namespace Xiyin.Core.Gacha;

// Link 有值时可以复制；否则 Problem 是要用户处理的问题，Failure 是没能确认链接是否有效
public sealed record GachaLinkCheck(
    GachaLink? Link,
    GachaUpdateKind? Problem = null,
    bool Expired = false,
    GachaApiResult? Failure = null);

public interface IGachaLinkChecker
{
    // 找到链接并查询一次，确认还有效；不保存记录，也不改任何文件
    Task<GachaLinkCheck> FindAsync(CancellationToken cancellationToken = default);
}

public sealed class GachaLinkChecker(
    IGameLocator locator,
    IGachaLogReader logReader,
    IGachaSyncService sync,
    IGachaApi api) : IGachaLinkChecker
{
    public async Task<GachaLinkCheck> FindAsync(CancellationToken cancellationToken = default)
    {
        var found = GachaLinkLookup.Find(locator, logReader, sync);
        var problem = found.Guidance ?? GachaUpdateKind.NeedOpenRecord;
        if (found.Link is not { } link)
        {
            return new GachaLinkCheck(null, problem);
        }

        var result = await api.QueryAsync(link, GachaSyncService.FirstPoolType, cancellationToken);
        return result.Status switch
        {
            GachaApiStatus.Success => new GachaLinkCheck(link),
            GachaApiStatus.ServerError => new GachaLinkCheck(null, problem, Expired: true),
            _ => new GachaLinkCheck(null, Failure: result),
        };
    }
}
