using Xiyin.Core.Activity;
using Xiyin.Core.Redeem;
using Xiyin.Core.Storage;
using Xiyin.Tests.Fakes;

namespace Xiyin.Tests.Redeem;

public sealed class RedeemServiceTests
{
    private readonly FakeRedeemApi _api = new();
    private readonly InMemorySettingStore _settings = new();
    private readonly FakeAccountList _accounts = new();
    private readonly ManualTimeProvider _time = new(RedeemSamples.Time(12, 5, 22));

    private readonly FakeActivityService _activities = new()
    {
        Data = new ActivityData(
            [new ActivityPeriod("活动", RedeemSamples.Time(11, 20, 10), RedeemSamples.Time(12, 22, 4))], [], RedeemSamples.Time(12, 5, 12)),
    };

    private RedeemService _service;

    public RedeemServiceTests()
    {
        _service = Create();
        _api.Search = RedeemSamples.Posts("postList", RedeemSamples.Post("100", RedeemSamples.Preview40, RedeemSamples.Time(12, 4, 11)));
        _api.Post = RedeemSamples.PostText(RedeemSamples.Preview40Text);
    }

    [Fact]
    public async Task 整个过程_按时间请求_反复进出不多请求()
    {
        // 离版本结束还早
        await ExpectAsync(RedeemSamples.Time(12, 5, 22));

        // 读到预告后，到前瞻当天都不请求
        await ExpectAsync(RedeemSamples.Time(12, 6, 12), "搜索", "正文");
        await ExpectAsync(RedeemSamples.Time(12, 8, 22));
        await ExpectAsync(RedeemSamples.Time(12, 11, 19, 39));

        // 开播 40 分钟后每 30 分钟找一次回顾
        await ExpectAsync(RedeemSamples.Time(12, 11, 19, 40), "列表");
        await ExpectAsync(RedeemSamples.Time(12, 11, 20, 9));
        await ExpectAsync(RedeemSamples.Time(12, 11, 20, 10), "列表");
        PublishReview();
        await ExpectAsync(RedeemSamples.Time(12, 11, 20, 45), "列表", "官方评论");

        // 当天只等官方的
        _api.Players.Add(RedeemSamples.Comments(RedeemSamples.People(1, 3, "TESTCODEA TESTCODEB TESTCODEC 12.14 00:00")));
        await ExpectAsync(RedeemSamples.Time(12, 11, 23, 50), "官方评论");
        Assert.Null(_service.Get());

        // 过了 0 点才统计玩家评论
        await ExpectAsync(RedeemSamples.Time(12, 12, 0), "官方评论", "玩家评论1");
        Assert.False(_service.Get()?.IsOfficial);
        Assert.Equal(["TESTCODEA", "TESTCODEB", "TESTCODEC"], _service.Get()?.Items.Select(i => i.Code));

        // 之后只看官方的，读到就停
        _api.Official = RedeemSamples.Comments((RedeemParser.OfficialUserId, RedeemSamples.Official40));
        await ExpectAsync(RedeemSamples.Time(12, 12, 5, 59));
        await ExpectAsync(RedeemSamples.Time(12, 12, 6), "官方评论");
        Assert.True(_service.Get()?.IsOfficial);
        Assert.Equal(["NEWFEDERATION", "CHAPTEROFTHEYEAR", "MECHREADY"], _service.Get()?.Items.Select(i => i.Code));
        await ExpectAsync(RedeemSamples.Time(12, 12, 22));
        await ExpectAsync(RedeemSamples.Time(12, 20, 22));
    }

    [Fact]
    public async Task 当天读到官方的_不用玩家评论_过期后消失()
    {
        await FindPreviewAsync();
        PublishReview();
        _api.Official = RedeemSamples.Comments((RedeemParser.OfficialUserId, RedeemSamples.Official40));
        _time.Now = RedeemSamples.Time(12, 11, 21);

        Assert.True(await _service.RefreshIfDueAsync());
        Assert.Equal(3, _service.Get()?.UnusedCount);
        Assert.Equal(["搜索", "正文", "列表", "官方评论"], _api.Calls);

        _time.Now = RedeemSamples.Time(12, 13, 23, 59);
        Assert.NotNull(_service.Get());
        _time.Now = RedeemSamples.Time(12, 14, 0);
        Assert.Null(_service.Get());
    }

    [Fact]
    public async Task 标题里写了时间_不读正文()
    {
        _api.Search = RedeemSamples.Posts(
            "postList",
            RedeemSamples.Post("100", "《鸣潮》4.0版本前瞻通讯将于2026年12月11日19:00正式播出", RedeemSamples.Time(12, 4, 11)));
        await ExpectAsync(RedeemSamples.Time(12, 6, 12), "搜索");
        await ExpectAsync(RedeemSamples.Time(12, 11, 19, 40), "列表");
    }

    [Fact]
    public async Task 只有以前的预告_每天一次_正文只读一次()
    {
        _api.Post = RedeemSamples.PostText("前瞻通讯将于2026年11月6日19:00正式播出");
        await ExpectAsync(RedeemSamples.Time(12, 6, 12), "搜索", "正文");
        await ExpectAsync(RedeemSamples.Time(12, 6, 20));
        await ExpectAsync(RedeemSamples.Time(12, 6, 21), "搜索");
        await ExpectAsync(RedeemSamples.Time(12, 7, 21), "搜索");
    }

    [Fact]
    public async Task 没读到预告_搜到回顾后照样能读到()
    {
        _api.Post = RedeemSamples.PostText("时间格式变了");
        await ExpectAsync(RedeemSamples.Time(12, 6, 22), "搜索", "正文");

        PublishReview();
        _api.Search = RedeemSamples.Posts("postList", RedeemSamples.Post("200", RedeemSamples.Review40, RedeemSamples.Time(12, 11, 20, 40)));
        _api.Official = RedeemSamples.Comments((RedeemParser.OfficialUserId, RedeemSamples.Official40));
        await ExpectAsync(RedeemSamples.Time(12, 11, 21), "搜索", "列表", "官方评论");
        Assert.NotNull(_service.Get());
    }

    [Fact]
    public async Task 只搜到以前的回顾_不读评论_之后不再找()
    {
        _api.Search = RedeemSamples.Posts("postList", RedeemSamples.Post("50", "3.8版本前瞻通讯内容回顾", RedeemSamples.Time(11, 6, 19, 40)));
        _api.List = RedeemSamples.Posts("list", RedeemSamples.Post("50", "3.8版本前瞻通讯内容回顾", RedeemSamples.Time(11, 6, 19, 40)));
        await ExpectAsync(RedeemSamples.Time(12, 6, 12), "搜索", "列表");
        await ExpectAsync(RedeemSamples.Time(12, 6, 21), "搜索");
    }

    [Fact]
    public async Task 失败也算一次()
    {
        _api.IsBroken = true;
        await ExpectAsync(RedeemSamples.Time(12, 6, 12), "搜索");
        await ExpectAsync(RedeemSamples.Time(12, 6, 20));
        _api.IsBroken = false;
        await ExpectAsync(RedeemSamples.Time(12, 6, 21), "搜索", "正文");
    }

    [Fact]
    public async Task 玩家评论_最多4页_人数不够不显示()
    {
        await FindPreviewAsync();
        PublishReview();
        for (var i = 0; i < 6; i++)
        {
            _api.Players.Add(RedeemSamples.CommentPage(true, RedeemSamples.People(1, 2, "TESTCODEA")));
        }

        await ExpectAsync(RedeemSamples.Time(12, 12, 9), "列表", "官方评论", "玩家评论1", "玩家评论2", "玩家评论3", "玩家评论4");
        Assert.Null(_service.Get());
    }

    [Fact]
    public async Task 已兑换的标记_可以取消_换成官方的后保留()
    {
        await FindPreviewAsync();
        PublishReview();
        _api.Players.Add(RedeemSamples.Comments(RedeemSamples.People(1, 3, "MECHREADY2 TESTCODEB")));
        _time.Now = RedeemSamples.Time(12, 12, 9);
        await _service.RefreshIfDueAsync();

        _service.SetUsed("TESTCODEB", true);
        _service.SetUsed("MECHREADY2", true);
        _service.SetUsed("MECHREADY2", false);
        Assert.Equal(1, _service.Get()?.UnusedCount);

        _api.Official = RedeemSamples.Comments((RedeemParser.OfficialUserId, "兑换码：【TESTCODEB】、【TESTCODEC】有效期至2026年12月14日00:00"));
        _time.Now = RedeemSamples.Time(12, 12, 15);
        Assert.True(await _service.RefreshIfDueAsync());
        Assert.Equal([new RedeemItem("TESTCODEB", true), new RedeemItem("TESTCODEC", false)], _service.Get()?.Items);
    }

    [Fact]
    public async Task 已兑换的标记_按主账号分开_多个账号时写角色名()
    {
        await FindPreviewAsync();
        PublishReview();
        _api.Official = RedeemSamples.Comments((RedeemParser.OfficialUserId, RedeemSamples.Official40));
        _time.Now = RedeemSamples.Time(12, 11, 21);
        await _service.RefreshIfDueAsync();
        _accounts.Add("100000001", "角色甲", isMain: true);
        _service.SetUsed("MECHREADY", true);
        Assert.Equal(2, _service.Get()?.UnusedCount);
        Assert.Equal("", _service.Get()?.RoleName);

        _accounts.Add("100000002", "角色乙", isMain: false);
        Assert.Equal("角色甲", _service.Get()?.RoleName);

        _accounts.Switch("100000002");
        Assert.Equal("角色乙", _service.Get()?.RoleName);
        Assert.Equal(3, _service.Get()?.UnusedCount);

        _accounts.Switch("100000001");
        Assert.Equal(2, _service.Get()?.UnusedCount);
    }

    [Fact]
    public async Task 本机不保存玩家信息()
    {
        await FindPreviewAsync();
        PublishReview();
        _api.Players.Add(RedeemSamples.Comments(RedeemSamples.People(1, 3, "TESTCODEA 冲冲冲")));
        _time.Now = RedeemSamples.Time(12, 12, 9);
        await _service.RefreshIfDueAsync();

        var saved = _settings.Get(SettingKeys.RedeemState);
        Assert.NotNull(saved);
        Assert.Contains("TESTCODEA", saved);
        Assert.DoesNotContain("10000000", saved);
        Assert.DoesNotContain("冲", saved);
        Assert.DoesNotContain("\\u51B2", saved);
    }

    [Theory]
    [InlineData("不是 JSON")]
    [InlineData("[]")]
    [InlineData("{\"lastCheck\":99999999999999999}")]
    public void 保存的内容坏了_当作没有(string text)
    {
        _settings.Set(SettingKeys.RedeemState, text);

        Assert.Null(_service.Get());
        _service.SetUsed("TESTCODEA", true);
    }

    // 每次都重新创建，等于重启汐音；连续检查两次，第二次不应该有请求
    private async Task ExpectAsync(DateTimeOffset now, params string[] calls)
    {
        _time.Now = now;
        _api.Calls.Clear();
        await _service.RefreshIfDueAsync();
        _service = Create();
        await _service.RefreshIfDueAsync();
        Assert.Equal(calls, _api.Calls);
    }

    private async Task FindPreviewAsync()
    {
        _time.Now = RedeemSamples.Time(12, 6, 12);
        await _service.RefreshIfDueAsync();
    }

    private void PublishReview() =>
        _api.List = RedeemSamples.Posts("list", RedeemSamples.Post("200", RedeemSamples.Review40, RedeemSamples.Time(12, 11, 20, 40)));

    private RedeemService Create() => new(_api, _activities, _accounts, _settings, _time, TimeSpan.Zero);
}
