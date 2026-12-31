using Xiyin.Core.Game;

namespace Xiyin.Core.Gacha;

// 找到的链接和来源；Guidance：日志里没有链接时，提示用户怎么做
public sealed record GachaLinkLookup(GachaLink? Link, GachaLinkSource Source, GachaUpdateKind? Guidance = null)
{
    // 日志里最新的链接优先，读不到时用上次成功的链接；更新记录和复制链接共用
    public static GachaLinkLookup Find(IGameLocator locator, IGachaLogReader logReader, IGachaSyncService sync)
    {
        var fromLog = locator.Locate() is { } directory ? logReader.FindLink(directory) : null;
        if (fromLog is { Status: GachaLinkStatus.Found, Link: { } link })
        {
            return new GachaLinkLookup(link, GachaLinkSource.Log);
        }

        var guidance = fromLog?.Status switch
        {
            null => GachaUpdateKind.NoGameDirectory,
            GachaLinkStatus.LoggingDisabled => GachaUpdateKind.LoggingDisabled,
            GachaLinkStatus.LogUnreadable => GachaUpdateKind.LogUnreadable,
            _ => GachaUpdateKind.NeedOpenRecord,
        };
        return new GachaLinkLookup(sync.GetSavedLink(), GachaLinkSource.Saved, guidance);
    }
}
