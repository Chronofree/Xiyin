namespace Xiyin.Tests.Activity;

// 按 2026-12-28 的真实返回缩短
internal static class ActivitySamples
{
    public const string Page = """
        {"code":200,"data":{"contentJson":{"sideModules":[
          {"type":"events-side","title":"角色活动唤取","content":{"tabs":[
            {"name":"沉溺猩红夜色","countDown":{"dateRange":["2026-12-22 10:00","2027-01-14 09:59"]}},
            {"name":"飞星自春天启航","countDown":{"dateRange":["2026-12-22 10:00","2027-01-14 09:59"]}}]}},
          {"type":"events-side","title":"武器活动唤取","content":{"tabs":[
            {"name":"魇欲","countDown":{"dateRange":["2026-12-22 10:00","2027-01-14 09:59"]}}]}},
          {"type":"hot-content-side","title":"版本活动","content":[
            {"title":"旷野赠礼","countDown":{"dateRange":["2026-12-22 11:00","2027-02-01 03:59"]}},
            {"title":"昔影寻踪","countDown":{"dateRange":["2026-12-31 04:00","2027-01-14 03:59"]}},
            {"title":"壳中之梦","countDown":{"dateRange":["2027-01-14 10:00","2027-02-01 03:59"]}},
            {"title":"终焉矩阵","countDown":{"dateRange":["2026-12-22 11:00","2027-01-20 03:59"]}},
            {"title":"布法罗淘金记"},
            {"title":"新邦旧痕","countDown":null},
            {"title":"铠影跃升","countDown":{"dateRange":[]}}]},
          {"type":"quick-entry","title":"热门推荐","content":{}}]}}}
        """;
}
