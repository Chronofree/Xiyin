using Xiyin.Core.Storage;

namespace Xiyin.Core.Community;

public interface ICommunityViewSettings
{
    string? GetSelectedAccount();

    void SetSelectedAccount(string key);
}

public sealed class CommunityViewSettings(ISettingStore settings) : ICommunityViewSettings
{
    public string? GetSelectedAccount() =>
        settings.Get(SettingKeys.CommunitySelectedAccount) is { Length: > 0 } key ? key : null;

    public void SetSelectedAccount(string key) =>
        settings.Set(SettingKeys.CommunitySelectedAccount, key);

    public static string KeyOf(CommunityAccount account) => KeyOf(account.UserId, account.RoleId);

    public static string KeyOf(CommunityRole role) => KeyOf(role.UserId, role.RoleId);

    // 记住的角色不在了用第一个（主账号排在最前）；没有账号返回 -1
    public static int ChooseAccount(IReadOnlyList<CommunityAccount> accounts, string? saved)
    {
        if (accounts.Count == 0)
        {
            return -1;
        }

        for (var i = 0; i < accounts.Count; i++)
        {
            if (KeyOf(accounts[i]) == saved)
            {
                return i;
            }
        }

        return 0;
    }

    private static string KeyOf(string userId, string roleId) => $"{userId}/{roleId}";
}
