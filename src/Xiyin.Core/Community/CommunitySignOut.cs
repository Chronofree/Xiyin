namespace Xiyin.Core.Community;

public sealed record SignOutResult(int Roles, int SignRecords, int TowerRecords, int BriefingRecords);

// 退出一个社区账号（它下面的所有角色）
public sealed class CommunitySignOut(
    ICommunityAccountStore accounts,
    ISignRecordStore signRecords,
    ITowerRecordStore towerRecords,
    IBriefingRecordStore briefingRecords,
    ISnapshotStore snapshots,
    AccessTokenCache tokens)
{
    // deleteRecords：同时删除本机的签到、深塔和简报记录
    public SignOutResult Run(string userId, bool deleteRecords)
    {
        var signDeleted = deleteRecords ? signRecords.DeleteUser(userId) : 0;
        var towerDeleted = deleteRecords ? towerRecords.DeleteUser(userId) : 0;
        var briefingDeleted = deleteRecords ? briefingRecords.DeleteUser(userId) : 0;
        snapshots.DeleteUser(userId);
        tokens.Invalidate(userId);
        var roles = accounts.RemoveUser(userId);
        return new SignOutResult(roles, signDeleted, towerDeleted, briefingDeleted);
    }
}
