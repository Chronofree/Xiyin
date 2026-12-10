namespace Xiyin.Core.Community;

public static class CommunityText
{
    public static string Describe<T>(CommunityResult<T> result) => result.Status switch
    {
        CommunityApiStatus.Success => "成功",
        CommunityApiStatus.ServerError => result.Message is { Length: > 0 } message ? message : $"服务器返回 {result.Code}",
        CommunityApiStatus.HttpError => $"网络请求失败（{result.Code}）",
        CommunityApiStatus.Timeout => "请求超时",
        CommunityApiStatus.NetworkError => "网络连接失败",
        CommunityApiStatus.LoginExpired => "登录已失效",
        _ => "返回内容无法识别",
    };
}
