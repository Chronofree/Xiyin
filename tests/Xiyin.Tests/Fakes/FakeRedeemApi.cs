using Xiyin.Core.Redeem;
using Xiyin.Tests.Redeem;

namespace Xiyin.Tests.Fakes;

// Calls：按顺序记录请求，用来检查次数
public sealed class FakeRedeemApi : IRedeemApi
{
    public List<string> Calls { get; } = [];

    public string Search { get; set; } = RedeemSamples.Posts("postList");

    public string List { get; set; } = RedeemSamples.Posts("list");

    public string Post { get; set; } = RedeemSamples.PostText("");

    public string Official { get; set; } = RedeemSamples.Comments();

    // 每页一项；超出的是空的
    public List<string> Players { get; } = [];

    public bool IsBroken { get; set; }

    public Task<string> SearchAsync() => Reply("搜索", Search);

    public Task<string> ListAsync() => Reply("列表", List);

    public Task<string> PostAsync(string postId) => Reply("正文", Post);

    public Task<string> CommentsAsync(string postId, bool officialOnly, int page) => officialOnly
        ? Reply("官方评论", Official)
        : Reply($"玩家评论{page}", page <= Players.Count ? Players[page - 1] : RedeemSamples.Comments());

    private Task<string> Reply(string name, string body)
    {
        Calls.Add(name);
        return IsBroken ? Task.FromException<string>(new HttpRequestException("测试")) : Task.FromResult(body);
    }
}
