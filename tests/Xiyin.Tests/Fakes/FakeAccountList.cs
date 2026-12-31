using Xiyin.Core.Community;

namespace Xiyin.Tests.Fakes;

// 只能读取的账号列表
public sealed class FakeAccountList : ICommunityAccountStore
{
    public List<CommunityAccount> Accounts { get; } = [];

    public void Add(string roleId, string name, bool isMain) =>
        Accounts.Add(new CommunityAccount(Accounts.Count + 1, "u" + roleId, roleId, name, isMain, true, false, DateTimeOffset.UnixEpoch));

    // 换主账号
    public void Switch(string roleId)
    {
        for (var i = 0; i < Accounts.Count; i++)
        {
            Accounts[i] = Accounts[i] with { IsMain = Accounts[i].RoleId == roleId };
        }
    }

    public IReadOnlyList<CommunityAccount> GetAll() => Accounts;

    public SaveLoginResult SaveLogin(IReadOnlyList<CommunityRole> roles, CommunityCredential credential, DateTimeOffset now) =>
        throw new NotSupportedException();

    public CommunityCredential? GetCredential(string userId) => throw new NotSupportedException();

    public void MarkLoginExpired(string userId) => throw new NotSupportedException();

    public void SetAutoSign(long accountId, bool enabled) => throw new NotSupportedException();

    public void SetMain(long accountId) => throw new NotSupportedException();

    public int RemoveUser(string userId) => throw new NotSupportedException();
}
