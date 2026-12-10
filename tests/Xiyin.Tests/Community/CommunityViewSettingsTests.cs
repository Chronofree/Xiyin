using Xiyin.Core.Community;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Community;

public sealed class CommunityViewSettingsTests
{
    private static readonly DateTimeOffset Added = DateTimeOffset.FromUnixTimeSeconds(1795156615);

    private static readonly CommunityAccount[] Accounts =
    [
        new(1, "u1", "r1", "a", true, true, false, Added),
        new(2, "u1", "r2", "b", false, true, false, Added),
        new(3, "u2", "r3", "c", false, true, false, Added),
    ];

    [Fact]
    public void 选择_没有记住时为null_能读回()
    {
        var settings = new CommunityViewSettings(new InMemorySettingStore());

        Assert.Null(settings.GetSelectedAccount());

        settings.SetSelectedAccount("u1/r2");

        Assert.Equal("u1/r2", settings.GetSelectedAccount());
    }

    [Fact]
    public void 账号和角色的键相同()
    {
        Assert.Equal("u1/r2", CommunityViewSettings.KeyOf(Accounts[1]));
        Assert.Equal("u1/r2", CommunityViewSettings.KeyOf(new CommunityRole("u1", "r2", "b")));
    }

    [Fact]
    public void 选中记住的角色()
    {
        Assert.Equal(2, CommunityViewSettings.ChooseAccount(Accounts, "u2/r3"));
    }

    [Fact]
    public void 记住的不在了或没记住_用第一个()
    {
        Assert.Equal(0, CommunityViewSettings.ChooseAccount(Accounts, "u9/r9"));
        Assert.Equal(0, CommunityViewSettings.ChooseAccount(Accounts, null));
    }

    [Fact]
    public void 没有账号_返回负一()
    {
        Assert.Equal(-1, CommunityViewSettings.ChooseAccount([], "u1/r1"));
    }
}
